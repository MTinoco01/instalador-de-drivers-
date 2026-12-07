using Core;
using System.IO;
using System.Text.RegularExpressions;

namespace Ui;

public partial class MainWindow
{
    readonly WindowsHost platform=WindowsHost.Detect();
    static bool Provisioned=>Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)
        .Equals(Broker.ProgramRoot,StringComparison.OrdinalIgnoreCase) &&
        File.Exists(Path.Combine(Broker.ProgramRoot,"InstallerWorker.exe"));

    string[] Requirements(ActionKind action)
    {
        var issues=new List<string>();
        if(!Provisioned)issues.Add("Execute Configurar-Auxiliar.cmd na pasta do projeto para instalar a cópia protegida em "+Broker.ProgramRoot+".");
        if(action is ActionKind.History or ActionKind.Reconcile or ActionKind.Probe)return issues.ToArray();
        if(platform.Block is string reason)issues.Add(reason);
        if(!NativeAvailable)issues.Add("Falta NativeBridge.dll. Use Preparar-Nativo.cmd para compilar a versão nativa.");
        try
        {
            var version=Storage.SqliteVersion();
            if(!Storage.MeetsSqliteMinimum(version))issues.Add($"SQLite {version} precisa de atualização. Feche o aplicativo e execute Atualizar-SQLite.cmd na pasta do projeto.");
        }
        catch(Exception ex){issues.Add("SQLite indisponível · "+ex.Message);}
        return issues.ToArray();
    }

    async Task<string> InstallationReport(Device? d)
    {
        var lines=new List<string>{platform.Label+(platform.Supported?" · plataforma compatível":"")};
        int blocked=0;
        void Issue(string reason){blocked++;lines.Add("Pendente · "+reason);}
        foreach(var problem in Requirements(ActionKind.Install))Issue(problem);
        try
        {
            var help=await WindowsHost.ReadPnpHelp();
            if(WindowsHost.HasCommands(help,ActionKind.Install))lines.Add("OK · PnPUtil permite exportar e adicionar pacotes.");
            else Issue("PnPUtil sem os comandos de exportação ou adição de pacotes.");
            lines.Add(WindowsHost.HasCommands(help,ActionKind.RemoveAbsent)
                ?"OK · PnPUtil oferece remoção individual de dispositivos."
                :"Remoção individual indisponível neste PnPUtil.");
        }
        catch(Exception ex){Issue("Não foi possível consultar o PnPUtil. "+ex.Message);}
        try{await Task.Run(BootEvidence.BeforeMutation);lines.Add("OK · Log de inicialização acessível.");}
        catch(Exception ex){Issue("Log de inicialização indisponível. "+ex.Message);}
        if(d!=null)
        {
            lines.Add("\nDispositivo selecionado · "+d.Name);
            if(d.Presence!=Presence.Present)Issue("O dispositivo não está confirmado como presente.");
            if(d.ActiveProblem is uint problem)Issue($"O dispositivo apresenta o código PnP {problem}.");
            if(Policy.Risk(d.ClassGuid)!="normal")Issue("A classe exige revisão antes de alterar o driver.");
            if(!Regex.IsMatch(d.InfPath??"",@"\Aoem[0-9]{1,8}\.inf\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                Issue("Sem INF OEM exportável para backup. INF atual · "+(d.InfPath??"ausente"));
            if(d.DriverDate==null || !Version.TryParse(d.DriverVersion,out _))Issue("Data ou versão instalada indisponível para comparação.");
        }
        else Issue("Selecione um dispositivo na primeira aba.");
        lines.Insert(1,$"Pré-verificação de instalação · {blocked} pendência(s).");
        lines.Add("\nO auxiliar ainda confere o pacote, a assinatura, o backup e o ponto de restauração antes de instalar.");
        return string.Join(Environment.NewLine,lines);
    }
}
