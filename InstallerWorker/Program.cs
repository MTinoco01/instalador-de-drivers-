using Core;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Text.Json;
using System.Text.RegularExpressions;

if(args.Length!=2 || !Regex.IsMatch(args[0],"^[a-f0-9]{64}$") || !int.TryParse(args[1],out var expectedPid)) return 2;
using var identity=WindowsIdentity.GetCurrent();
if(identity.User==null || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) ||
    !Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(Broker.ProgramRoot,StringComparison.OrdinalIgnoreCase)) return 3;
Archives.Ordinary(Broker.ProgramRoot);
string sid=identity.User.Value;
using var pipe=Broker.Server(args[0],sid);
using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
var ct=timeout.Token;
await pipe.WaitForConnectionAsync(ct);
if(!Broker.GetNamedPipeClientProcessId(pipe.SafePipeHandle,out var pid) || pid!=expectedPid) return 4;
using var client=Process.GetProcessById(expectedPid);
if(client.SessionId!=Process.GetCurrentProcess().SessionId ||
    !string.Equals(client.MainModule?.FileName,Path.Combine(Broker.ProgramRoot,"Ui.exe"),StringComparison.OrdinalIgnoreCase)) return 5;
Reply reply;
try
{
    byte[] frame=await Broker.Receive(pipe,0,ct);
    bool authenticated=false;
    pipe.RunAsClient(()=>{
        using var token=WindowsIdentity.GetCurrent(true);
        authenticated=token?.User?.Value==sid && token.IsAuthenticated;
    });
    if(!authenticated || client.HasExited) throw new UnauthorizedAccessException();
    var request=JsonSerializer.Deserialize<Request>(frame,Manifests.Wire)??throw new InvalidDataException();
    if(request.Protocol!=1 || request.Nonce!=args[0] || request.Operation==Guid.Empty || !Enum.IsDefined(request.Action) ||
        request.Expires<DateTimeOffset.UtcNow || request.Expires>DateTimeOffset.UtcNow.AddMinutes(5) ||
        request.Bytes is <0 or >Archives.MaxBytes || request.ManifestBytes is <0 or >33554432 ||
        request.Instance.Length>512 || request.Instance.Any(char.IsControl) ||
        (request.Action==ActionKind.Install)!=(request.Bytes>0 && request.ManifestBytes>0)) throw new InvalidDataException("Pedido inválido.");
    ProtectRoot();
    using var exclusive=new FileStream(Path.Combine(Broker.StateRoot,"operation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    string root=Path.Combine(Broker.StateRoot,"Transactions",request.Nonce);
    Directory.CreateDirectory(root);Archives.Ordinary(root);
    byte[] manifest=new byte[request.ManifestBytes];
    int seq=1;
    for(int i=0;i<manifest.Length;)
    {
        var part=await Broker.Receive(pipe,seq++,ct);
        if(part.Length>manifest.Length-i) throw new InvalidDataException();
        part.CopyTo(manifest,i);i+=part.Length;
    }
    if(request.Action==ActionKind.Install)
    {
        using var output=new FileStream(Path.Combine(root,"package.zip"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        for(long left=request.Bytes;left>0;)
        {
            var chunk=await Broker.Receive(pipe,seq++,ct);
            if(chunk.Length>left) throw new InvalidDataException();
            output.Write(chunk);left-=chunk.Length;
        }
        output.Flush(true);
    }
    if(client.HasExited || DateTimeOffset.UtcNow>request.Expires) throw new UnauthorizedAccessException();
    reply=new(true,Engine.Run(request,root,manifest,sid));
}
catch(Exception e){reply=new(false,e.Message);}
await Broker.Send(pipe,0,JsonSerializer.SerializeToUtf8Bytes(reply,Manifests.Wire),CancellationToken.None);
pipe.WaitForPipeDrain();
return reply.Ok?0:1;

static void ProtectRoot()
{
    var admins=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
    var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
    var acl=new DirectorySecurity();
    acl.SetAccessRuleProtection(true,false);acl.SetOwner(admins);
    foreach(var id in new[]{admins,system}) acl.AddAccessRule(new FileSystemAccessRule(id,FileSystemRights.FullControl,
        InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
    var dir=new DirectoryInfo(Broker.StateRoot);
    if(!dir.Exists) dir.Create(acl);
    Archives.Ordinary(dir.FullName);
    var actual=dir.GetAccessControl();
    if(!actual.AreAccessRulesProtected || !admins.Equals(actual.GetOwner(typeof(SecurityIdentifier))) ||
        actual.GetAccessRules(true,true,typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Any(r=>!admins.Equals(r.IdentityReference) && !system.Equals(r.IdentityReference)))
        throw new UnauthorizedAccessException("ACL inválida em ProgramData. Provisionamento recusado.");
    // Uma raiz pré-criada com conteúdo de terceiros não é aceita.
    foreach(var child in dir.EnumerateFileSystemInfos("*",SearchOption.TopDirectoryOnly))
    {
        Archives.Ordinary(child.FullName);
        FileSystemSecurity security=child is DirectoryInfo d?d.GetAccessControl():((FileInfo)child).GetAccessControl();
        if(security.GetAccessRules(true,true,typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(r=>!admins.Equals(r.IdentityReference) && !system.Equals(r.IdentityReference)))
            throw new UnauthorizedAccessException("Proprietário inesperado no armazenamento de sistema.");
    }
}

