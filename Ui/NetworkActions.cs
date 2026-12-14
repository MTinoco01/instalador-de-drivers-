using Core;
using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
namespace Ui;
public partial class MainWindow
{
    EventWaitHandle? endTraffic;
    const string QosScript="""
        $ErrorActionPreference='Stop'
        try {
            Import-Module (Join-Path $PSHOME 'Modules\NetQos\NetQos.psd1')
            $game=Get-Process -Id GAMEID
            if($game.StartTime.ToUniversalTime().Ticks -ne BIRTH -or !$game.Path){exit 2}
            $owner=Get-Process -Id OWNERID
            $stop=[Threading.EventWaitHandle]::OpenExisting('EVENTNAME')
            if($stop.WaitOne(0)){exit 2}
            $policy=New-NetQosPolicy -Name 'EVENTNAME' -PolicyStore ActiveStore -AppPathNameMatchCondition $game.Path -DSCPAction 46
            try {
                while(!$stop.WaitOne(1000) -and !$game.HasExited -and !$owner.HasExited){}
            }finally{
                Remove-NetQosPolicy -Name 'EVENTNAME' -PolicyStore ActiveStore -Confirm:$false
            }
        }catch{exit 1}
        """;
    void TrafficActions(Panel p,Func<GameApp?> current)
    {
        var shell=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        LabelLine(p,"QoS marca os pacotes do jogo até o fim da sessão. O efeito depende da rede. Exige autorização do Windows.");
        var bar=Bar(p);
        var state=Add(p,new TextBlock{TextWrapping=System.Windows.TextWrapping.Wrap});
        Local(bar,"Solicitar prioridade de rede",()=>{
            if(current() is not GameApp app||!GameBoost.Running(app))return "Inicie uma partida no Booster.";
            if(endTraffic!=null)return "Já há uma solicitação de QoS.";
            if(!Ask($"Solicitar ao Windows uma política temporária de rede para {app.Name}?"))return "Cancelado.";
            string key="MTinocoQos"+Guid.NewGuid().ToString("N");
            string script=QosScript.Replace("GAMEID",app.Pid.ToString()).Replace("BIRTH",app.Started.ToString())
                .Replace("OWNERID",Environment.ProcessId.ToString()).Replace("EVENTNAME",key);
            var done=new EventWaitHandle(false,EventResetMode.ManualReset,key);
            try{
                var info=new ProcessStartInfo(shell){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Environment.SystemDirectory};
                foreach(var arg in new[]{"-NoProfile","-NonInteractive","-Command",script})info.ArgumentList.Add(arg);
                var child=Process.Start(info)??throw new InvalidOperationException();
                endTraffic=done;
                state.Text="QoS solicitada. A marcação pode ser ignorada pelo roteador.";
                _=Monitor(child,done);
                return "Solicitação enviada ao Windows.";
            }catch{done.Dispose();throw;}
        });
        async Task Monitor(Process child,EventWaitHandle done){
            try{
                await child.WaitForExitAsync();
                state.Text=child.ExitCode==0?"QoS encerrada.":"Não foi possível concluir a operação de QoS. Confira as políticas do Windows.";
            }catch(Exception ex){state.Text=ex.Message;}
            finally{endTraffic=null;done.Dispose();child.Dispose();}
        }
        Local(bar,"Encerrar QoS",()=>{endTraffic?.Set();return "Encerramento solicitado.";});
        LabelLine(p,"Downloads BITS do usuário. A pausa é manual e persiste até você retomar. Downloads de lojas e navegadores com gerenciador próprio ficam fora desta lista.");
        var jobs=Add(p,new ComboBox());
        var buttons=Bar(p);
        Task<string> Bits(string command)=>ExecuteTool(shell,"-NoProfile -NonInteractive -Command \""+command+"\"");
        ButtonFor(buttons,"Listar downloads",async ()=>{
            string list=await Bits("Get-BitsTransfer -ErrorAction Stop | Where-Object TransferType -eq Download | ForEach-Object { '{0} {1} {2}' -f $_.JobId,$_.JobState,$_.DisplayName }");
            var valid=list.Split('\n').Where(x=>x.Length>36&&Guid.TryParse(x[..36],out _)).ToArray();
            jobs.ItemsSource=valid;jobs.SelectedIndex=valid.Length>0?0:-1;
            return valid.Length>0?$"{valid.Length} downloads.":list.StartsWith("Comando")?"Nenhum download BITS.":list;
        });
        foreach(bool pause in new[]{true,false})ButtonFor(buttons,pause?"Pausar download":"Retomar download",async ()=>{
            if(jobs.SelectedItem is not string item||!Guid.TryParse(item[..36],out var id))return "Selecione uma transferência BITS.";
            if(!Ask((pause?"Pausar ":"Retomar ")+item+"?"))return "Cancelado.";
            string action=pause?"Suspend-BitsTransfer":"Resume-BitsTransfer -Asynchronous";
            return await Bits($"Get-BitsTransfer -JobId '{id:D}' -ErrorAction Stop | Where-Object TransferType -eq Download | {action} -ErrorAction Stop");
        });
    }
}
