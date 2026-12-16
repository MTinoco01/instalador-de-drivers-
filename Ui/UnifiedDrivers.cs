using Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Ui;

public partial class MainWindow
{
    Option[] scanLocal=[];
    Offer[] scanOffers=[];
    DriverLine[] driverLines=[];
    bool scanOnline,scanPartial;

    sealed record DriverLine(DriverChoice Choice) : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        string? stage;
        public string Status=>stage??(CanUpdate?DriverPlan.Priority(Choice)+" | "+DriverPlan.Rating(Choice):Source);
        public void SetStage(string? value){
            stage=value;PropertyChanged?.Invoke(this,new(nameof(Status)));
        }
        public Device Device=>Choice.Device;
        public bool CanUpdate=>Choice.CanUpdate;
        public bool Review=>!CanUpdate && (Choice.Local!=null || Choice.Windows!=null || Choice.Catalog!=null);
        public string Caption=>CanUpdate?(Choice.Local!=null?"Instalar":Provisioned?"Atualizar":"Baixar"):
            Review && Choice.Local==null?"Verificar":"Detalhes";
        public string Subtitle=>Device.ActiveProblem is uint code?$"Problema do Windows · {code}":
            Device.Provider??Device.Manufacturer??Device.ClassName??"";
        public string Installed=>Device.DriverVersion??(Device.InfPath==null?"Sem driver":"Não informada");
        public string Latest=>Choice.Version?.ToString()??(Review?"A confirmar":"Sem oferta");
        public string Accent=>CanUpdate?"#79E2AD":Review?"#FFCA88":"#AAA9B5";
        public string Source=>Choice.Local!=null?"Pacote local":Choice.Windows!=null?"Windows Update":
            Choice.Catalog!=null?"Catálogo · a confirmar":"";
        public string Description=>$"{Device.Name}\n{Subtitle}\n{Device.InstanceId}";
        public string Detail=>(string.IsNullOrEmpty(Source)?"":Source+" | "+DriverPlan.Priority(Choice)+"\n")+OfferDetail;
        string OfferDetail=>Choice.Local!=null?$"{DriverPlan.Rating(Choice)} | {Choice.Local.Summary}":Choice.Windows?.Offer.Title??Choice.Catalog?.Title??
            "Nenhuma versão mais recente identificada nas fontes consultadas.";
    }

    async Task<Option[]> ReadLocal(Snapshot scan,Device[] devices)
    {
        var profile=prefs.Order;
        var matches=await Task.Run(()=>{
            var catalog=Catalog.Read();
            var now=DateTimeOffset.UtcNow;
            return devices.SelectMany(d=>Matching.Rank(MatchRequest.From(d,scan.Host,profile),
                catalog.Targets,catalog.Revocations,now).Select(c=>new Option(d,c))).ToArray();
        });
        return matches.Where(o=>!prefs.Ignored.Any(i=>i.Applies(o.Device,o.Match.Target))).ToArray();
    }

    string ScanSummary()
    {
        if(driverLines.Any(r=>r.CanUpdate))
            return Provisioned?"Confira o pacote e autorize a instalação ao clicar em Atualizar.":
                "Use Baixar para verificar o pacote. A instalação requer a edição protegida.";
        if(driverLines.Any(r=>r.Review && r.Choice.Local==null))return "Use Verificar para conferir se o pacote serve para o seu dispositivo.";
        return scanOnline?"Nenhuma versão mais recente nas fontes consultadas.":"Ative a pesquisa online e clique em Novo scan para ampliar a busca.";
    }

    void ShowDrivers(Device[] devices,bool searching)
    {
        var eq=StringComparer.OrdinalIgnoreCase;
        var local=scanLocal.ToLookup(o=>o.Device.InstanceId,o=>o.Match,eq);
        var windows=UpdateRow.Map(devices,scanOffers).Where(r=>r.Device!=null).ToLookup(r=>r.Device!.InstanceId,eq);
        var hints=discovered.ToLookup(c=>c.Instance,eq);
        driverLines=devices.DistinctBy(d=>d.InstanceId,eq).Select(d=>new DriverLine(DriverChoice.Select(
            d,local[d.InstanceId],windows[d.InstanceId],hints[d.InstanceId])))
            .OrderByDescending(r=>r.CanUpdate).ThenByDescending(r=>r.Device.ActiveProblem!=null)
            .ThenByDescending(r=>DriverPlan.Eligible(r.Choice)).ThenByDescending(r=>r.Review).ThenBy(r=>r.Device.Name).ToArray();
        foreach(var line in driverLines)line.SetStage(transfers.GetValueOrDefault(line.Device.InstanceId));
        int count=driverLines.Count(r=>r.CanUpdate);
        UpdateAll.Visibility=searching||queueStop==null&&!driverLines.Any(r=>DriverPlan.Eligible(r.Choice)&&(Provisioned||r.Choice.Windows!=null))?Visibility.Collapsed:Visibility.Visible;
        if(queueStop==null)UpdateAll.Content=Provisioned?"Atualizar todos":"Preparar atualizações";
        ResultTitle.Text=searching?"Buscando atualizações…":count switch{
            0=>"Nenhuma atualização identificada",1=>"1 atualização disponível",_=>$"{count} atualizações disponíveis"};
        string mode=scanOnline?"Pesquisa online":"Pesquisa local";
        Coverage.Text=$"{driverLines.Length} dispositivos   |   {driverLines.Count(r=>r.Review)} para verificar   |   {mode}"+
            (!searching && scanPartial?"   |   Busca parcial":"");
        choices.ItemsSource=scanLocal;
        choices.SelectedIndex=scanLocal.Length>0?0:-1;
        StartPanel.Visibility=Visibility.Collapsed;
        bool entering=Dashboard.Visibility!=Visibility.Visible;
        Dashboard.Visibility=Visibility.Visible;
        if(entering&&Motion)Reveal(Dashboard,235);
        Findings.IsEnabled=!searching;
        RenderFindings();
    }

    void FilterFindings(object sender,RoutedEventArgs e)
    {
        if(Findings!=null && FindingSearch!=null && FindingFilter!=null)RenderFindings();
    }
    void RenderFindings()
    {
        string term=FindingSearch.Text.Trim();
        var visible=driverLines.Where(r=>FindingFilter.SelectedIndex switch{
            1=>r.CanUpdate,2=>r.Review,3=>r.Device.ActiveProblem!=null,_=>true
        }).Where(r=>term.Length==0 || $"{r.Description} {r.Installed} {r.Latest} {r.Source} {r.Device.Provider}"
            .Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
        Findings.ItemsSource=visible;
        NoDrivers.Visibility=visible.Length==0?Visibility.Visible:Visibility.Collapsed;
    }

    async void RowAction(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:DriverLine line} || scanning)return;
        if(running || busy || importing || waiting!=null){ScanHint.Text="Aguarde a operação em andamento.";return;}
        var device=line.Device;
        if(!line.CanUpdate && !line.Review){
            DriverDialog.Details(this,device,line.Installed,line.Detail).ShowDialog();
            return;
        }
        var scan=current;
        if(scan==null || !scan.Devices.Contains(device) || Status.Text.StartsWith("Varredura incompleta")){
            ScanHint.Text="O inventário mudou. Clique em Novo scan para atualizar a lista.";return;
        }
        busy=true;
        Rescan.IsEnabled=Findings.IsEnabled=UpdateAll.IsEnabled=false;
        ScanProgress.Visibility=Visibility.Visible;
        try{
            var choice=line.Choice;
            if(choice.Local!=null && line.Review){
                new DriverDialog(this,device.Name,"Versão instalada   "+line.Installed,"Revisar compatibilidade",
                    choice.Local.Summary,DescribeMatch(new(device,choice.Local)),warning:true).ShowDialog();
                return;
            }
            if(choice.Local!=null && Requirements(ActionKind.Install) is {Length:>0} missing){
                var reason=Provisioned?string.Join("\n",missing):
                    "A prévia não instala drivers. A instalação pelo aplicativo exige a edição protegida com o auxiliar administrativo.";
                ScanHint.Text=reason;
                if(!Provisioned){
                    if(Ask($"{line.Description}\n{line.Installed} → {line.Latest}\n\n{reason}\n\nAbrir as atualizações opcionais do Windows para procurar esse driver?"))
                        Process.Start(new ProcessStartInfo("ms-settings:windowsupdate-optionalupdates"){UseShellExecute=true});
                }
                else new DriverDialog(this,device.Name,"Versão instalada   "+line.Installed,"Preparar instalação",
                    reason,string.Join("\n",missing),warning:true).ShowDialog();
                return;
            }
            if(choice.Local==null){
                var next=Provisioned?"A instalação exige outra confirmação.":"A prévia apenas baixa e verifica o pacote.";
                if(!Ask($"{device.Name}\n{line.Detail}\n\nBaixar o pacote de {line.Source} e verificar a compatibilidade?\n{next}"))return;
                ScanHint.Text="Baixando e verificando o pacote…";
                var reports=await FetchDriver(line);
                if(stop.IsCancellationRequested)return;
                if(current!=scan){ScanHint.Text="O inventário mudou. Faça um novo scan.";return;}
                var ranked=await RankImported(device,reports);
                if(current!=scan){ScanHint.Text="O inventário mudou. Faça um novo scan.";return;}
                scanLocal=scanLocal.Concat(ranked).DistinctBy(o=>(o.Device.InstanceId,o.Match.Target.Id)).ToArray();
                if(choice.Windows!=null)scanOffers=scanOffers.Where(o=>o!=choice.Windows.Offer).ToArray();
                if(choice.Catalog!=null)discovered=discovered.Where(c=>c!=choice.Catalog).ToArray();
                var verified=DriverChoice.Select(device,ranked.Select(o=>o.Match),[],[]);
                ShowDrivers(scan.Devices.Where(d=>d.Presence==Presence.Present).ToArray(),false);
                Findings.IsEnabled=false;
                if(!verified.CanUpdate || verified.Local==null){
                    ScanHint.Text="O pacote não confirmou uma atualização compatível. Nenhum driver instalado.";return;
                }
                if(!line.CanUpdate || verified.Version!=choice.Version){
                    ScanHint.Text=$"O pacote indica a versão {verified.Version}. Confira a lista antes de atualizar.";return;
                }
                if(Requirements(ActionKind.Install) is {Length:>0} blocked){
                    ScanHint.Text=$"Versão {verified.Version} baixada e verificada. "+(Provisioned?string.Join(" ",blocked):
                        "Para instalar, use a edição protegida ou consulte as atualizações opcionais do Windows.");
                    return;
                }
                choice=verified;
            }
            if(current!=scan || running){ScanHint.Text="O inventário mudou. Faça um novo scan.";return;}
            ScanHint.Text="Aguardando autorização para atualizar o driver…";
            Stage(line,"Backup e instalação");
            ScanHint.Text=await InstallDriver(new(device,choice.Local!));
            Notify(device.Name+" | "+ScanHint.Text);
        }
        catch(Exception ex){
            LogFailure("Atualização de driver",ex);
            ScanHint.Text="Operação interrompida. "+ex.Message;
            DriverDialog.Failure(this,device.Name,"Atualização de driver",ex);
        }
        finally{Stage(line,null);busy=false;ScanProgress.Visibility=Visibility.Collapsed;Rescan.IsEnabled=Findings.IsEnabled=UpdateAll.IsEnabled=true;}
    }
}
