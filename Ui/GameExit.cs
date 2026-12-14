using Core;
using System.Diagnostics;

namespace Ui;
sealed class GameExit:IDisposable
{
    readonly string exe;
    Process? process;
    public GameExit(GameApp game){
        exe=game.Name+".exe";
        try{
            process=Process.GetProcessById(game.Pid);
            if(process.StartTime.ToUniversalTime().Ticks!=game.Started){Dispose();return;}
            _=process.Handle;
        }catch(Exception){Dispose();}
    }
    public void Dispose(){process?.Dispose();process=null;}
    public ExitReport? Read(){
        try{
            if(process?.HasExited==true){
                var code=process.ExitCode;
                return new(exe,code,DateTimeOffset.Now,Failure:code<0);
            }
        }catch(Exception){}
        return null;
    }
    public static ExitReport Diagnose(ExitReport exit){
        var notes=new List<string>();
        bool crash=exit.Failure;
        if(exit.Code is int code && code!=0)notes.Add($"Saída 0x{code:X8}. "+(code switch{
            unchecked((int)0xC0000005)=>"Violação de acesso. Verifique arquivos, mods e sobreposições.",
            unchecked((int)0xC0000017) or unchecked((int)0xC000012D)=>"Falha de alocação. Confira memória comprometida e paginação.",
            _=>"O código sozinho não identifica a causa."}));
        foreach(string name in new[]{"Application","System"}){
            try{
                using var log=new EventLog(name);
                int n=log.Entries.Count;
                for(int i=n-1;i>=Math.Max(0,n-350);i--){
                    var entry=log.Entries[i];
                    var age=(exit.End.LocalDateTime-entry.TimeGenerated).TotalSeconds;
                    if(age>60)break;
                    if(age< -15)continue;
                    long id=entry.InstanceId&65535;
                    if(name=="Application"&&id is 1000 or 1001 or 1002&&
                        entry.ReplacementStrings.Any(s=>s.Equals(exit.Exe,StringComparison.OrdinalIgnoreCase)||s.EndsWith("\\"+exit.Exe,StringComparison.OrdinalIgnoreCase))){
                        notes.Add($"Windows registrou falha ou travamento de {exit.Exe} (evento {id}).");crash=true;
                    }
                    if(name=="System"&&id==2004&&entry.Source.Contains("Resource-Exhaustion"))
                        notes.Add("O Windows registrou falta de memória. Confira a paginação e o consumo por aplicativo.");
                    if(name=="System"&&id==4101&&entry.Source=="Display")
                        notes.Add("O driver gráfico se recuperou perto da saída. Confira a versão instalada.");
                }
            }catch(Exception){notes.Add("Registro "+name+" indisponível.");}
        }
        return exit with{Failure=crash,Checked=true,Findings=string.Join("\n",notes.Distinct())};
    }
}
