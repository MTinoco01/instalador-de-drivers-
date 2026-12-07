using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Core;

public enum ActionKind { Install, Restore, History, Reconcile, RemoveAbsent, Probe }
public record Request(int Protocol,string Nonce,ActionKind Action,Guid Operation,string Instance,string Target,
    string Baseline,string Key,long Bytes,int ManifestBytes,DateTimeOffset Expires);
public record Reply(bool Ok,string Message);
public static class Broker
{
    public static string ProgramRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Atualizador");
    public static string StateRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Atualizador");
    public static string Baseline(Device d)=>Manifests.Hash(new {d.InstanceId,d.ClassGuid,d.HardwareIds,d.CompatibleIds,
        d.InfPath,d.InfSection,d.DriverVersion,d.DriverDate,d.Provider,d.MatchingDeviceId,d.DriverRank,d.Presence,d.ActiveProblem,d.ConfigRet});
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("kernel32.dll",SetLastError=true)]
    internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafePipeHandle CreateNamedPipeW(string name,uint access,uint mode,uint instances,uint output,uint input,uint timeout,ref Security sa);
    [StructLayout(LayoutKind.Sequential)] struct Security {public int Size;public nint Descriptor;public int Inherit;}
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string s,uint version,out nint descriptor,nint size);
    [DllImport("kernel32.dll")] static extern nint LocalFree(nint memory);
    internal static void Validate(Request r,string nonce,DateTimeOffset now)
    {
        bool install=r.Action==ActionKind.Install;
        bool signed=install || r.Action==ActionKind.Restore;
        bool device=install || r.Action==ActionKind.RemoveAbsent;
        static bool Field(string? value,bool required,int max)=>value!=null && value.Length<=max &&
            !value.Any(char.IsControl) && (required?!string.IsNullOrWhiteSpace(value):value.Length==0);
        if(r.Protocol!=1 || r.Nonce!=nonce || nonce.Length!=64 || nonce.Any(c=>!char.IsAsciiHexDigitLower(c)) ||
            r.Operation==Guid.Empty || !Enum.IsDefined(r.Action) || r.Expires<=now || r.Expires>now.AddMinutes(5) ||
            r.Bytes is <0 or >Archives.MaxBytes || (r.Bytes>0)!=install ||
            r.ManifestBytes is <0 or >33554432 || (r.ManifestBytes>0)!=signed ||
            !Field(r.Instance,device,512) || !Field(r.Baseline,device,64) || !Field(r.Target,install,512) ||
            !Field(r.Key,signed,1024) || (device && (r.Baseline.Length!=64 || r.Baseline.Any(c=>!char.IsAsciiHexDigit(c)))))
            throw new InvalidDataException("Pedido administrativo inválido ou expirado.");
    }
    internal static bool SameCaller(NamedPipeServerStream pipe,string sid)
    {
        bool authenticated=false;
        pipe.RunAsClient(()=>{
            using var token=WindowsIdentity.GetCurrent(true);
            authenticated=token?.User?.Value==sid && token.IsAuthenticated;
        });
        return authenticated;
    }
    internal static NamedPipeServerStream Server(string nonce,string sid)
    {
        // O cliente de integridade média pode conectar. Nenhum outro SID comum recebe acesso.
        string acl=$"D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGW;;;{sid})S:(ML;;NW;;;ME)";
        if(!ConvertStringSecurityDescriptorToSecurityDescriptorW(acl,1,out var sd,0)) throw new System.ComponentModel.Win32Exception();
        try
        {
            var sa=new Security{Size=Marshal.SizeOf<Security>(),Descriptor=sd};
            var handle=CreateNamedPipeW(@"\\.\pipe\Atualizador-"+nonce,0x40080003,0x8,1,65536,65536,0,ref sa);
            if(handle.IsInvalid) throw new System.ComponentModel.Win32Exception();
            return new NamedPipeServerStream(PipeDirection.InOut,true,false,handle);
        }
        finally{LocalFree(sd);}
    }
    // Cabeçalho little-endian com sequência e comprimento. Um pedido por conexão.
    internal static async Task Send(Stream pipe,int sequence,ReadOnlyMemory<byte> body,CancellationToken ct)
    {
        if(body.Length is <=0 or >262144) throw new InvalidDataException("Quadro inválido.");
        byte[] header=new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header,sequence);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4),body.Length);
        await pipe.WriteAsync(header,ct);await pipe.WriteAsync(body,ct);
    }
    internal static async Task<byte[]> Receive(Stream pipe,int sequence,CancellationToken ct)
    {
        byte[] header=new byte[8];await pipe.ReadExactlyAsync(header,ct);
        int n=BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if(BinaryPrimitives.ReadInt32LittleEndian(header)!=sequence || n is <=0 or >262144) throw new InvalidDataException("Quadro inválido.");
        byte[] data=new byte[n];await pipe.ReadExactlyAsync(data,ct);return data;
    }
    public static async Task<Reply> Call(ActionKind action,Device? device=null,Target? target=null,Guid operation=default)
    {
        string exe=Path.Combine(ProgramRoot,"InstallerWorker.exe");
        if(!File.Exists(exe) || !Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(ProgramRoot,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Abra a cópia provisionada em Arquivos de Programas para usar o auxiliar UAC.");
        Archives.Ordinary(exe);
        string nonce=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        byte[] manifest=[];string key="";
        if(action is ActionKind.Install or ActionKind.Restore)
        {
            if(action==ActionKind.Install && (target==null || device==null)) throw new ArgumentException();
            var publication=Manifests.Publish((k,r,v)=>(Key:Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()),
                Data:JsonSerializer.SerializeToUtf8Bytes(Manifests.Sign(k,r,"local/approval",v,DateTimeOffset.UtcNow),Manifests.Wire)));
            key=publication.Key;manifest=publication.Data;
            if(manifest.Length>32*1024*1024) throw new InvalidDataException("Manifesto grande demais.");
        }
        var request=new Request(1,nonce,action,operation==default?Guid.NewGuid():operation,device?.InstanceId??"",target?.Id??"",
            device==null?"":Baseline(device),key,target?.Bytes??0,manifest.Length,DateTimeOffset.UtcNow.AddMinutes(5));
        Validate(request,nonce,DateTimeOffset.UtcNow);
        using var worker=Process.Start(new ProcessStartInfo(exe,$"{nonce} {Environment.ProcessId}") {
            UseShellExecute=true,Verb="runas",WorkingDirectory=ProgramRoot
        })??throw new InvalidOperationException("Auxiliar indisponível.");
        using var pipe=new NamedPipeClientStream(".","Atualizador-"+nonce,PipeDirection.InOut,PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var ct=timeout.Token;
        await pipe.ConnectAsync(30000,ct);
        if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var pid) || pid!=worker.Id || worker.HasExited ||
            worker.SessionId!=Process.GetCurrentProcess().SessionId) throw new UnauthorizedAccessException();
        await Send(pipe,0,JsonSerializer.SerializeToUtf8Bytes(request,Manifests.Wire),ct);
        int seq=1;
        for(int i=0;i<manifest.Length;i+=262144) await Send(pipe,seq++,manifest.AsMemory(i,Math.Min(262144,manifest.Length-i)),ct);
        if(target!=null)
        {
            using var file=File.OpenRead(Catalog.Blob(target.Hash));
            if(file.Length!=target.Bytes) throw new InvalidDataException();
            byte[] buffer=new byte[262144];
            for(int n;(n=await file.ReadAsync(buffer,ct))>0;) await Send(pipe,seq++,buffer.AsMemory(0,n),ct);
        }
        return JsonSerializer.Deserialize<Reply>(await Receive(pipe,0,ct),Manifests.Wire)??throw new InvalidDataException();
    }
}

