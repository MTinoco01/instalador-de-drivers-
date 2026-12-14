using Core;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Ui;
public partial class MainWindow
{
    readonly List<Process> pauses=[];
    void ResumeApps(){
        foreach(var helper in pauses){
            try{helper.StandardInput.Close();}catch(Exception ex){LogFailure("Retomar",ex);}
            helper.Dispose();
        }
        pauses.Clear();
    }
    static string WindowsStatus(){
        object? mode=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar","AutoGameModeEnabled",null);
        var lines=new List<string>{"Modo de Jogo    "+(mode is 1?"Ativado":mode is 0?"Desativado":"Padrão do Windows")};
        string[] names=["GameBar","GameBarFTServer","Discord","RTSS","GameOverlayUI","NVIDIA Overlay","NVIDIA Share","Overwolf"];
        var matches=new HashSet<string>();
        bool sync=false;
        using var self=Process.GetCurrentProcess();
        int session=self.SessionId;
        foreach(var p in Process.GetProcesses())using(p)try{
            if(p.SessionId!=session)continue;
            if(names.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase))matches.Add(p.ProcessName);
            if(p.ProcessName=="OneDrive")sync=true;
        }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        lines.Add("OneDrive    "+(sync?"Em execução":"Não detectado"));
        if(matches.Count>0)lines.Add("Apps com possível sobreposição    "+string.Join(", ",matches));
        if(matches.Count>1)lines.Add("Se houver travamentos, teste uma sobreposição por vez. Um aplicativo aberto pode ter o painel desligado.");
        if(MemoryInfo.Read() is {} memory)lines.Add(memory+$"\nMargem de memória comprometida    {memory.Limit-memory.Used:F1} GiB"+
            (memory.Low?"    Revise o consumo e a paginação em Saúde.":""));
        return string.Join("\n",lines);
    }
    void WindowsTools(Panel p,Func<GameApp[]> chosen){
        var bar=Bar(p);
        var result=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap});
        ButtonFor(bar,"Diagnosticar Windows",async ()=>{
            result.Text=await Task.Run(WindowsStatus);
            return "Diagnóstico local de memória, sobreposições e Modo de Jogo.";
        });
        Local(bar,"Modo de Jogo",()=>{
            Process.Start(new ProcessStartInfo("ms-settings:gaming-gamemode"){UseShellExecute=true});
            return "Confira o Modo de Jogo no Windows.";
        });
        Local(bar,"Como pausar o OneDrive",()=>{
            result.Text="Na bandeja do Windows, abra a nuvem do OneDrive, clique na engrenagem e escolha Pausar sincronização. Selecione a duração. Para antecipar o retorno, use Retomar sincronização.";
            return "A pausa é confirmada no OneDrive.";
        });
        LabelLine(p,"Marque um navegador, Spotify ou VLC em Segundo plano antes de ativar. A suspensão temporária congela a janela e pode interromper chamadas e downloads.");
        var buttons=Bar(p);
        ButtonFor(buttons,"Suspender selecionados",async ()=>{
            if(!ownsBoost||!GameBoost.Pending)return "Ative uma sessão primeiro.";
            if(pauses.Count>0)return "Retome os aplicativos antes de selecionar outros.";
            var selected=chosen().Where(a=>AppPause.Allowed(a.Name)).Distinct().ToArray();
            if(selected.Length==0)return "Nenhuma janela compatível marcada.";
            if(!Ask("Suspender por até 15 minutos ou até restaurar a sessão?\n"+string.Join("\n",selected.Select(x=>x.Name))))return "Cancelado.";
            foreach(var app in selected){
                if(!ownsBoost||stop.IsCancellationRequested||!GameBoost.Running(app))continue;
                var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,CreateNoWindow=true};
                info.ArgumentList.Add("--pausa");info.ArgumentList.Add(app.Pid.ToString());info.ArgumentList.Add(app.Started.ToString());
                var helper=Process.Start(info)??throw new InvalidOperationException();
                try{
                    var answer=await helper.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
                    if(answer=="OK"&&ownsBoost&&!stop.IsCancellationRequested){pauses.Add(helper);continue;}
                }catch(Exception ex){LogFailure("Suspensão",ex);}
                helper.StandardInput.Close();helper.Dispose();
            }
            return $"{pauses.Count} de {selected.Length} janelas suspensas. Os processos auxiliares podem continuar ativos.";
        });
        Local(buttons,"Retomar agora",()=>{ResumeApps();return "Retomada solicitada.";});
        timer.Tick+=(_,_)=>{
            if(pauses.Count>0&&pauses.All(x=>x.HasExited)){ResumeApps();output.Text="Suspensão temporária encerrada.";}
        };
    }
}
