using Core;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Xml.Linq;

namespace Ui;

public partial class MainWindow
{
    static string HealthSummary(Sensors.Report sensors)
    {
        var findings=new List<string>();
        int? Read(string name,string log,string condition,Func<Dictionary<string,string>,string> describe)
        {
            try{
                var query=new EventLogQuery(log,PathType.LogName,
                    $"*[System[({condition}) and TimeCreated[timediff(@SystemTime) <= 604800000]]]")
                    {ReverseDirection=true};
                using var reader=new EventLogReader(query);
                int count=0;
                while(count<100){
                    using var entry=reader.ReadEvent();
                    if(entry==null)break;
                    if(++count>4)continue;
                    var values=XElement.Parse(entry.ToXml()).Descendants()
                        .Where(x=>x.Name.LocalName=="Data"&&x.Attribute("Name")!=null)
                        .GroupBy(x=>x.Attribute("Name")!.Value)
                        .ToDictionary(g=>g.Key,g=>g.First().Value);
                    findings.Add($"{entry.TimeCreated:dd/MM HH:mm}    {describe(values)}");
                }
                findings.Add($"{name}    {count}"+(count==100?" ou mais":""));
                return count;
            }catch(Exception ex)when(ex is EventLogException or UnauthorizedAccessException or System.Security.SecurityException or System.Xml.XmlException){
                findings.Add(name+"    Registro indisponível");return null;
            }
        }
        var bsod=Read("Telas azuis","System","EventID=1001 and Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting']",
            v=>"Código de parada    "+v.GetValueOrDefault("param1","Não informado").Split(' ')[0]);
        var failures=Read("Falhas ou travamentos","Application",
            "(EventID=1000 and Provider[@Name='Application Error']) or (EventID=1002 and Provider[@Name='Application Hang'])",
            v=>v.GetValueOrDefault("AppName",v.GetValueOrDefault("ExeFileName","Aplicativo"))+"    "+v.GetValueOrDefault("ExceptionCode",""));
        var starts=Read("Atrasos na inicialização","Microsoft-Windows-Diagnostics-Performance/Operational","EventID=101",
            v=>v.GetValueOrDefault("Name",v.GetValueOrDefault("FriendlyName","Aplicativo"))+
                (v.TryGetValue("DegradationTime",out var ms)?$"    Atraso de {ms} ms":""));
        double? free=null;
        try{
            var system=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            if(system.TotalSize>0)free=system.AvailableFreeSpace*100d/system.TotalSize;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        var score=HealthScore.Evaluate(sensors.Usage,free,sensors.CpuTemp,sensors.GpuTemp,failures,bsod,starts);
        string title=score.Value is int n?$"Saúde estimada    {n} de 100":"Saúde sem dados suficientes";
        return title+"\n"+(score.Advice.Length>0?string.Join("\n",score.Advice):"Sem alertas entre os dados disponíveis.")+
            "\n\nPontuação proporcional aos critérios disponíveis\n"+string.Join("    |    ",score.Criteria)+
            "\n\nEventos dos últimos 7 dias\n"+string.Join("\n",findings)+"\n\nHardware";
    }
}
