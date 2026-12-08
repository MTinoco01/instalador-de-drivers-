using Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text.Json;
using static ScannerCases;

static class PipeCases
{
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);

    public static async Task Client(string nonce,uint parent)
    {
        if(nonce.Length!=64 || !nonce.All(Uri.IsHexDigit)) throw new ArgumentException(nameof(nonce));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct=timeout.Token;
        using var pipe=new NamedPipeClientStream(".","Atualizador-"+nonce,PipeDirection.InOut,
            PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(5000,ct);
        Check(GetNamedPipeServerProcessId(pipe.SafePipeHandle,out var pid) && pid==parent,"PID do servidor");
        var request=new Request(1,nonce,ActionKind.Probe,Guid.NewGuid(),"","","","",0,0,DateTimeOffset.UtcNow.AddMinutes(2));
        await Broker.Send(pipe,0,JsonSerializer.SerializeToUtf8Bytes(request,Manifests.Wire),ct);
        var reply=JsonSerializer.Deserialize<Reply>(await Broker.Receive(pipe,0,ct),Manifests.Wire);
        Check(reply is {Ok:true} && reply.Message==request.Operation.ToString("N"),"resposta da operação");
    }

    static async Task SeparateProcesses(string sid)
    {
        string nonce=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct=timeout.Token;
        using var server=Broker.Server(nonce,sid);
        var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        if(Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(PipeCases).Assembly.Location);
        info.ArgumentList.Add("--pipe-client");
        info.ArgumentList.Add(nonce);
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        using var child=Process.Start(info)!;
        try
        {
            await server.WaitForConnectionAsync(ct);
            Check(Broker.GetNamedPipeClientProcessId(server.SafePipeHandle,out var pid) &&
                pid==child.Id && pid!=Environment.ProcessId,"PID do processo filho");
            var frame=await Broker.Receive(server,0,ct);
            Check(Broker.SameCaller(server,sid) && !Broker.SameCaller(server,"S-1-0-0"),"SID entre processos");
            var request=JsonSerializer.Deserialize<Request>(frame,Manifests.Wire)!;
            Broker.Validate(request,nonce,DateTimeOffset.UtcNow);
            Check(request.Action==ActionKind.Probe,"consulta entre processos");
            var reply=new Reply(true,request.Operation.ToString("N"));
            await Broker.Send(server,0,JsonSerializer.SerializeToUtf8Bytes(reply,Manifests.Wire),ct);
            await child.WaitForExitAsync(ct);
            Check(child.ExitCode==0,"cliente terminou com sucesso");
            Console.WriteLine("Pipe entre processos OK (sem UAC)");
        }
        finally
        {
            if(!child.HasExited) child.Kill();
        }
    }

    static async Task Frames()
    {
        // Testa o enquadramento sem depender de temporização entre processos.
        static async Task RejectAsync<T>(Func<Task> operation) where T:Exception
        {
            try { await operation(); }
            catch(T) { return; }
            throw new Exception($"Esperado {typeof(T).Name}");
        }
        static Task<byte[]> Read(byte[] data)=>Broker.Receive(new MemoryStream(data),0,default);
        await RejectAsync<EndOfStreamException>(()=>Read([0,0,0]));
        await RejectAsync<EndOfStreamException>(()=>Read([0,0,0,0,2,0,0,0,42]));
        await RejectAsync<InvalidDataException>(()=>Read([1,0,0,0,1,0,0,0,42]));
        await RejectAsync<InvalidDataException>(()=>Read(new byte[8]));
        await RejectAsync<InvalidDataException>(()=>Read([0,0,0,0,255,255,255,255]));
        await RejectAsync<InvalidDataException>(()=>Read([0,0,0,0,1,0,4,0]));
        using var wire=new MemoryStream();
        await RejectAsync<InvalidDataException>(()=>Broker.Send(wire,0,Array.Empty<byte>(),default));
        await RejectAsync<InvalidDataException>(()=>Broker.Send(wire,0,new byte[262145],default));
        Check(wire.Length==0,"envio rejeitado sem escrita parcial");
        var maximum=new byte[262144];
        maximum[^1]=123;
        await Broker.Send(wire,0,maximum,default);
        await Broker.Send(wire,1,new byte[]{42},default);
        wire.Position=0;
        await RejectAsync<OperationCanceledException>(()=>Broker.Receive(wire,0,new CancellationToken(true)));
        Check((await Broker.Receive(wire,0,default)).SequenceEqual(maximum),"limite inclusivo do pipe");
        Check((await Broker.Receive(wire,1,default)).Single()==42 && wire.Position==wire.Length,"quadros consecutivos");
        Console.WriteLine("IPC OK: limites, truncamento, sequencia e cancelamento");
    }
    public static async Task Run()
    {
        string nonce=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var now=DateTimeOffset.UtcNow;
        var q=new Request(1,nonce,ActionKind.Probe,Guid.NewGuid(),"","","","",0,0,now.AddMinutes(2));
        Broker.Validate(q,nonce,now);
        Broker.Validate(q with{Action=ActionKind.Restore,Key="key",ManifestBytes=1},nonce,now);
        var install=q with{Action=ActionKind.Install,Instance="device",Baseline=new string('a',64),Target="id",Key="key",Bytes=1,ManifestBytes=1};
        Broker.Validate(install,nonce,now);
        Broker.Validate(q with{Action=ActionKind.RemoveAbsent,Instance=install.Instance,Baseline=install.Baseline},nonce,now);
        foreach(var bad in new[]{q with{Nonce="wrong"},q with{Action=(ActionKind)999},q with{Bytes=1},
            q with{Instance="device"},q with{ManifestBytes=1},q with{Expires=now},q with{Operation=Guid.Empty},
            q with{Action=ActionKind.Restore},install with{ManifestBytes=0},install with{Bytes=0},install with{Baseline="bad"}})
            Reject<InvalidDataException>(()=>Broker.Validate(bad,nonce,now));
        using var identity=WindowsIdentity.GetCurrent();
        string sid=identity.User!.Value;
        await Frames();
        await SeparateProcesses(sid);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var ct=timeout.Token;
        using var server=Broker.Server(nonce,sid);
        using var client=new NamedPipeClientStream(".","Atualizador-"+nonce,PipeDirection.InOut,
            PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
        await Task.WhenAll(server.WaitForConnectionAsync(ct),client.ConnectAsync(5000,ct));
        Check(Broker.GetNamedPipeClientProcessId(server.SafePipeHandle,out var pid) && pid==Environment.ProcessId,"PID do cliente");
        await Broker.Send(client,0,JsonSerializer.SerializeToUtf8Bytes(q,Manifests.Wire),ct);
        var frame=await Broker.Receive(server,0,ct);
        Check(Broker.SameCaller(server,sid) && !Broker.SameCaller(server,"S-1-0-0"),"SID do cliente");
        var received=JsonSerializer.Deserialize<Request>(frame,Manifests.Wire)!;
        Broker.Validate(received,nonce,now);
        Check(received==q,"pedido tipado");
        await Broker.Send(server,0,JsonSerializer.SerializeToUtf8Bytes(new Reply(true,"ok"),Manifests.Wire),ct);
        var reply=JsonSerializer.Deserialize<Reply>(await Broker.Receive(client,0,ct),Manifests.Wire);
        Check(reply is {Ok:true,Message:"ok"},"resposta do pipe");
        Console.WriteLine("Named Pipe local OK · PID, SID, pedido, resposta e rejeições (sem elevação)");
    }
}
