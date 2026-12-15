using Core;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Ui;

sealed class FrameBridge : IDisposable
{
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint id);
    readonly CancellationTokenSource shutdown=new();
    readonly Action<double> sample;
    public volatile string Status="Aguardando autorização do Windows";
    public volatile bool Running=true;
    public FrameBridge(Action<double> sample)=>this.sample=sample;

    internal static string Failure(int code)=>code switch{
        1223=>"Autorização recusada. O jogo continua sem a captura auxiliar.",
        5=>"Windows negou acesso à captura de FPS.",
        1168=>"O processo do jogo foi encerrado ou mudou.",
        87=>"Processo ou sessão inválida.",
        0=>"Captura encerrada.",
        _=>$"Falha na captura de FPS (código {code})."
    };

    internal async Task Run(GameApp game,bool elevate=true)
    {
        var token=shutdown.Token;
        try{
            if(!GameBoost.Running(game)){Status=Failure(1168);return;}
            string exe=Path.Combine(AppContext.BaseDirectory,"FpsWorker.exe");
            using var expected=typeof(FrameBridge).Assembly.GetManifestResourceStream("Ui.FpsWorker");
            if(expected==null||!File.Exists(exe)){Status="Auxiliar ausente. Use a prévia nativa.";return;}
            Archives.Ordinary(exe);
            using var file=File.OpenRead(exe);
            if(!SHA256.HashData(file).SequenceEqual(SHA256.HashData(expected))){
                Status="Auxiliar de FPS diferente da compilação. Captura bloqueada.";return;
            }
            string key=Guid.NewGuid().ToString("N");
            using var server=new NamedPipeServerStream("MTinocoFrames"+key,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,65536,4096);
            var start=new ProcessStartInfo(exe){
                UseShellExecute=elevate,CreateNoWindow=true,Verb=elevate?"runas":"",WindowStyle=ProcessWindowStyle.Hidden,
                WorkingDirectory=Environment.SystemDirectory,
                Arguments=$"{key} {Environment.ProcessId} {game.Pid} {new DateTime(game.Started,DateTimeKind.Utc).ToFileTimeUtc()}"};
            token.ThrowIfCancellationRequested();
            using var worker=Process.Start(start)??throw new InvalidOperationException("Falha ao iniciar o auxiliar.");
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var connection=server.WaitForConnectionAsync(timeout.Token);
            var exit=worker.WaitForExitAsync(token);
            if(await Task.WhenAny(connection,exit)==exit && !server.IsConnected){
                await exit;Status=Failure(worker.ExitCode);return;
            }
            await connection;
            if(!GetNamedPipeClientProcessId(server.SafePipeHandle,out uint pid)||pid!=worker.Id){
                Status="Origem da captura não confirmada.";return;
            }
            Status="Iniciando captura DirectX";
            var buffer=new byte[4096];
            int pending=0;
            while(!token.IsCancellationRequested){
                int n=await server.ReadAsync(buffer.AsMemory(pending),token);
                if(n==0)break;
                int length=pending+n;
                int offset=0;
                while(offset+4<=length){
                    uint us=BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset,4));
                    offset+=4;
                    if(us==0)Status="Captura autorizada. Aguardando quadros DirectX.";
                    else if(us<=2000000){sample(us/1000d);Status="Captura ativa. Aguardando novos quadros.";}
                }
                pending=length-offset;
                if(pending!=0)Buffer.BlockCopy(buffer,offset,buffer,0,pending);
            }
            if(await Task.WhenAny(exit,Task.Delay(1500,token))==exit && !token.IsCancellationRequested)Status=Failure(worker.ExitCode);
            else Status="Captura desconectada.";
        }
        catch(Win32Exception ex){Status=Failure(ex.NativeErrorCode);}
        catch(OperationCanceledException){Status=token.IsCancellationRequested?"Captura encerrada.":"O auxiliar não respondeu a tempo.";}
        catch(Exception ex){Status="FPS indisponível · "+ex.Message;}
        finally{Running=false;shutdown.Dispose();}
    }
    public void Dispose(){try{shutdown.Cancel();}catch(ObjectDisposedException){}}
}
