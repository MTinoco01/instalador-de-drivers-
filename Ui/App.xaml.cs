using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ui;
public partial class App : System.Windows.Application
{
    // A saída de depuração não abre um console na área de trabalho.
    internal const string DeveloperSignature = """
        █   █ ▀▀█▀▀ ▀                     █▀▀▀█  ▄█
        ██ ██   █                         █  ▄█   █
        █ ▀ █   █   █ █▀▀▄ █▀▀█ █▀▀▀ █▀▀█ █ ▄ █   █
        █   █   █   █ █  █ █  █ █    █  █ █▀  █   █
        █   █   █   █ █  █ █▄▄█ █▄▄▄ █▄▄█ █▄▄▄█  ▄█▄
        Tecnologia para Todos

        </> Desenvolvido por MTinoco01
        Atualizador local | Game Booster

        Curioso com o código? Conheça meu GitHub
        https://github.com/MTinoco01
        """;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        if(e.Args.FirstOrDefault()=="--pausa"){
            Shutdown(AppPause.Run(e.Args));
            return;
        }
        Trace.WriteLine(DeveloperSignature);
        base.OnStartup(e);
    }
}

// A dedicated instance owns the pause. Closing the controller closes its pipe even after a crash.
static class AppPause
{
    public static bool Allowed(string name)=>name.ToLowerInvariant() is "spotify" or "vlc" or "chrome" or "msedge" or "firefox" or "brave" or "opera";
    [DllImport("ntdll.dll")]static extern int NtSuspendProcess(IntPtr target);
    [DllImport("ntdll.dll")]static extern int NtResumeProcess(IntPtr target);
    public static int Run(string[] args){
        if(args.Length!=3||!Console.IsInputRedirected||!Console.IsOutputRedirected||
           !int.TryParse(args[1],out var pid)||!long.TryParse(args[2],out var birth))return 1;
        try{
            using var app=Process.GetProcessById(pid);
            using var self=Process.GetCurrentProcess();
            var handle=app.Handle;
            if(app.SessionId!=self.SessionId||app.StartTime.ToUniversalTime().Ticks!=birth||
                !Allowed(app.ProcessName)||app.MainWindowHandle==0)return 2;
            if(NtSuspendProcess(handle)!=0)return 3;
            try{
                Console.WriteLine("OK");Console.Out.Flush();
                Task.Run(()=>Console.ReadLine()).Wait(TimeSpan.FromMinutes(15));
            }finally{if(!app.HasExited)NtResumeProcess(handle);}
            return 0;
        }catch(Exception){return 4;}
    }
}
