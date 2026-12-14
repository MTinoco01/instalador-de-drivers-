using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ui;

public partial class MainWindow
{
    bool scanning;
    ListBox choices=null!;
    void SetupNavigation()
    {
        var icons=new Dictionary<string,string>{
            ["Início"]="\uE80F",["Dispositivos"]="\uE772",["Atualizações"]="\uE895",
            ["Resultados"]="\uE9D5",["Fontes"]="\uE8B7",
            ["Backups"]="\uE777",["Diagnóstico"]="\uE90F",["Game Boost"]="\uE7FC",["Saúde"]="\uEB51",["Configurações"]="\uE713"};
        foreach(TabItem tab in Pages.Items)
        {
            var name=tab.Header.ToString()!;
            tab.Tag=icons.GetValueOrDefault(name,"\uE8FD");
            tab.ToolTip=name;
            ToolTipService.SetPlacement(tab,System.Windows.Controls.Primitives.PlacementMode.Right);
            ToolTipService.SetInitialShowDelay(tab,150);
            System.Windows.Automation.AutomationProperties.SetName(tab,name);
        }
        output.Visibility=Visibility.Collapsed;
        Pages.SelectionChanged+=async (_,e)=>{
            if(e.OriginalSource!=Pages)return;
            output.Visibility=Pages.SelectedItem==Home?Visibility.Collapsed:Visibility.Visible;
            if(Pages.SelectedItem is TabItem {Header:"Game Boost"})
            {
                output.Text=GameBoost.Pending?"Use Restaurar sessão para desfazer os ajustes.":"Desempenho aplica o plano Alto desempenho e pode aumentar o consumo de energia.";
                return;
            }
            if(Pages.SelectedItem is TabItem {Header:"Saúde"}){output.Text="Use Verificar saúde ou calcule uma prévia de limpeza.";return;}
            if(Pages.SelectedItem!=Home && current==null && !scanning && !running)await Refresh(true);
        };
    }
    void Navigate(string title)=>Pages.SelectedItem=Pages.Items.Cast<TabItem>().First(t=>Equals(t.Header,title));
    void GoDevices(object sender,RoutedEventArgs e){Search.Clear();Filter.SelectedIndex=0;Pages.SelectedItem=DevicesTab;}
    void GoUpdates(object sender,RoutedEventArgs e)=>Pages.SelectedItem=updatesTab;
    void GoSources(object sender,RoutedEventArgs e)=>Navigate("Fontes");
    void StopSearch(object sender,RoutedEventArgs e){vendorWait?.Cancel();if(catalogWait!=null)catalogWait.Cancel();else waiting?.Cancel();}
    void ResetScan(object sender,RoutedEventArgs e)
    {
        Dashboard.Visibility=Visibility.Collapsed;
        StartPanel.Visibility=Visibility.Visible;
        Welcome.Text="Verifique os drivers do seu PC";
        ScanHint.Text="Escolha as fontes e inicie uma nova verificação.";
        ScanButton.Focus();
    }
    void SelectDevice(Device d)
    {
        GoDevices(this,new RoutedEventArgs());
        var found=current?.Devices.FirstOrDefault(x=>x.InstanceId.Equals(d.InstanceId,StringComparison.OrdinalIgnoreCase));
        if(found==null){output.Text="Dispositivo indisponível. Faça um novo scan.";return;}
        Rows.SelectedItem=found;Rows.ScrollIntoView(found);
    }

    async void RunScan(object sender,RoutedEventArgs e)
    {
        if(scanning || running || busy || waiting!=null){ScanHint.Text="Aguarde a operação atual e tente novamente.";return;}
        scanning=true;
        bool online=Online.IsChecked==true;
        ScanButton.IsEnabled=Online.IsEnabled=WebCatalog.IsEnabled=VendorOnline.IsEnabled=false;
        ScanLabel.Text="•••";
        Welcome.Text="Verificando seu computador";
        ScanHint.Text="Lendo dispositivos e versões instaladas…";
        try
        {
            var before=current;
            await Refresh(current==null);
            if(current==null || current==before || Status.Text.StartsWith("Varredura incompleta")){
                Welcome.Text="Não foi possível concluir a leitura";ScanHint.Text=Status.Text;return;
            }
            var scan=current;
            var devices=scan.Devices.Where(d=>d.Presence==Presence.Present).ToArray();
            var profile=prefs.Order;
            var notes=new List<string>();
            bool partial=scan.ErrorCount!=0;
            if(partial)notes.Add($"Ocorrências de leitura no inventário · {scan.ErrorCount}.");
            ScanHint.Text=$"Comparando {devices.Length} dispositivos com o catálogo local…";
            Option[] local=[];
            try
            {
                var matches=await Task.Run(()=>{
                    var catalog=Catalog.Read();
                    var now=DateTimeOffset.UtcNow;
                    var rows=devices.SelectMany(d=>Matching.Rank(MatchRequest.From(d,scan.Host,profile),
                        catalog.Targets,catalog.Revocations,now).Select(c=>new Option(d,c))).ToArray();
                    return (rows,catalog.Targets.Length);
                });
                local=matches.rows.Where(o=>!prefs.Ignored.Any(i=>i.Applies(o.Device,o.Match.Target))).ToArray();
                if(matches.Length==0)notes.Add("Nenhum INF indexado localmente. Use Fontes ou importe um pacote encontrado para comparar.");
            }
            catch(Exception ex){partial=true;notes.Add("Catálogo indisponível. "+ex.Message);}
            using var vendorStop=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            bool vendorOnline=VendorOnline.IsChecked==true;
            vendorWait=vendorStop;
            var vendorTask=Task.Run(()=>VendorCatalog.Search(VendorCatalog.Plan(devices,scan.Host),scan.Host,vendorOnline,vendorStop.Token));
            ScanHint.Text=online?"Consultando o Windows Update online…":"Consultando o cache local do Windows Update…";
            StopWaiting.Visibility=Visibility.Visible;
            StopWaiting.Content="Parar de esperar pelo Windows Update";
            bool fresh=await SearchOffers(online);
            if(stop.IsCancellationRequested)return;
            if(!fresh){partial=true;notes.Add("Windows Update sem resposta nova. "+queryState.Text);}
            var windows=fresh?UpdateRow.Map(devices,offers??[]):Array.Empty<UpdateRow>();
            if(!await Discover(devices,WebCatalog.IsChecked==true,notes))partial=true;
            if(stop.IsCancellationRequested)return;
            ScanHint.Text="Organizando catálogos dos fabricantes…";
            StopWaiting.Content="Parar busca nos fabricantes";
            vendors=[];
            try{
                vendors=await vendorTask;
                if(stop.IsCancellationRequested)return;
                var failures=vendors.Where(v=>v.Failed).Select(v=>v.Source.Vendor).Distinct().ToArray();
                if(failures.Length>0){partial=true;notes.Add("Consulta incompleta em "+string.Join(", ",failures)+". Veja Fabricantes.");}
                if(vendors.Length>0)notes.Add($"Fabricantes · {vendors.Length} fontes, {vendors.Sum(v=>v.Rows.Length)} versões para revisão. Portais e versões comerciais não contam como atualizações verificadas.");
            }
            catch(Exception ex){partial=true;notes.Add("Fabricantes · "+ex.Message);}
            ShowDashboard(devices,local,windows,notes,partial,online);
        }
        catch(Exception ex){Welcome.Text="Verificação interrompida";ScanHint.Text=ex.Message;}
        finally{
            vendorWait=null;scanning=false;ScanLabel.Text="Iniciar";ScanButton.IsEnabled=Online.IsEnabled=WebCatalog.IsEnabled=VendorOnline.IsEnabled=true;
            StopWaiting.Visibility=Visibility.Collapsed;
        }
    }

    void ShowDashboard(Device[] devices,Option[] local,UpdateRow[] windows,List<string> notes,bool partial,bool online)
    {
        findings.Clear();
        var candidates=local.Where(o=>o.Match.Decision!="Bloqueado").ToArray();
        var problems=devices.Where(d=>d.ActiveProblem!=null).ToArray();
        int count=candidates.Length+windows.Length+discovered.Length;
        DeviceCount.Text=devices.Length.ToString();OfferCount.Text=count.ToString();ProblemCount.Text=problems.Length.ToString();
        ResultTitle.Text=partial?"Verificação parcial":count>0?"Confira os drivers encontrados":"Nenhuma oferta nas fontes consultadas";
        Coverage.Text=$"{DateTime.Now:dd/MM/yyyy HH:mm}   ·   Catálogo local e Windows Update {(online?"online":"em cache")}   ·   Nenhuma instalação automática";
        if(local.Length>candidates.Length)notes.Add($"Alternativas bloqueadas pelas regras locais · {local.Length-candidates.Length}.");
        if(count>0)notes.Add("Uma oferta pode aparecer em mais de uma fonte. No Windows Update, a versão vem do título e precisa ser confirmada no INF.");
        if(!online && WebCatalog.IsChecked!=true && VendorOnline.IsChecked!=true)notes.Add("Para pesquisar na internet, escolha Novo scan e marque as fontes online.");
        ScanNotes.Text=string.Join("\n",notes);
        choices.ItemsSource=local;choices.SelectedIndex=local.Length>0?0:-1;
        foreach(var item in candidates){
            var t=item.Match.Target;
            bool newer=item.Device.ActiveProblem==null && item.Match.Pair==0 &&
                !string.IsNullOrWhiteSpace(item.Device.Provider) &&
                string.Equals(item.Device.Provider,t.Provider,StringComparison.OrdinalIgnoreCase) &&
                Version.TryParse(item.Device.DriverVersion,out var installed) && t.Version>installed;
            AddFinding(newer?1:2,item.Device.InstanceId,item.Device.Name,$"Catálogo local   ·   {t.Provider}   ·   {item.Match.Decision}\nInstalada {item.Device.DriverVersion??"desconhecida"}   →   {t.Version}   ·   {t.Date:dd/MM/yyyy}",
                "Comparar",()=>{choices.ItemsSource=local;choices.SelectedItem=item;Navigate("Resultados");choices.ScrollIntoView(item);});
        }

        foreach(var row in windows){
            AddFinding(row.IndicatesNewerVersion?1:2,row.Device?.InstanceId,row.Device?.Name??row.Offer.Title,$"Windows Update   ·   {row.Provider}   ·   {row.Assessment}\nInstalada {row.Installed}   ·   Oferta {row.Offered}   ·   {row.Date}",
                "Ver oferta",()=>{
                    Pages.SelectedItem=updatesTab;
                    var hit=offersGrid.Items.OfType<UpdateRow>().FirstOrDefault(x=>x.Offer==row.Offer && x.Device?.InstanceId==row.Device?.InstanceId);
                    offersGrid.SelectedItem=hit;
                    if(hit!=null)offersGrid.ScrollIntoView(hit);else output.Text="A lista mudou. Faça outro scan.";
                });
        }
        foreach(var group in discovered.GroupBy(x=>x.Instance,StringComparer.OrdinalIgnoreCase)){
            var first=group.First();
            AddFinding(2,first.Instance,first.Device,
                $"Catálogo Microsoft   ·   {group.Count()} pacote(s) para conferir\nInstalada {first.Installed}   ·   {first.Hardware[0]}\nA pesquisa por ID ainda não confirma a compatibilidade.",
                "Ver pacotes",()=>ShowBatch(first.Instance));
        }
        foreach(var v in vendors)
            AddFinding(4,null,v.Source.Vendor+" · "+v.Source.Product,
                v.Status+"\n"+(v.Rows.Length==0?"Suporte oficial · consulta assistida":$"{v.Rows.Length} versões para revisar · "+string.Join(", ",v.Rows.Select(r=>r.Component+" "+r.Version))),
                "Ver fonte",()=>ShowVendor(v));
        foreach(var d in problems)AddFinding(3,d.InstanceId,d.Name,DeviceAdvice.Describe(d),"Ver dispositivo",()=>SelectDevice(d));
        int newerDevices=findings.Where(x=>x.Group==1).Select(x=>x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if(!partial && count==0 && vendors.Any(v=>v.Rows.Length>0))ResultTitle.Text="Confira as referências dos fabricantes";
        if(!partial && newerDevices>0)ResultTitle.Text=newerDevices==1?"1 dispositivo com versão mais recente para conferir":$"{newerDevices} dispositivos com versões mais recentes para conferir";
        FindingFilter.SelectedIndex=0;
        FindingSearch.Clear();
        RenderFindings();
        StartPanel.Visibility=Visibility.Collapsed;Dashboard.Visibility=Visibility.Visible;
        Dashboard.ScrollToTop();
    }

    sealed record Finding(int Group,string? Id,string Title,string Description,string ActionLabel,Action Open);
    readonly List<Finding> findings=[];
    void AddFinding(int group,string? id,string title,string description,string label,Action open)=>
        findings.Add(new(group,id,title,description,label,open));
    void FilterFindings(object sender,RoutedEventArgs e)
    {
        if(Findings!=null && FindingSearch!=null && FindingFilter!=null)RenderFindings();
    }
    void RenderFindings()
    {
        Findings.Children.Clear();
        string query=FindingSearch.Text.Trim();
        string[] headings=["","Versões mais recentes para conferir","Ofertas que precisam de revisão","Problemas do Windows","Fabricantes e suporte oficial"];
        foreach(var group in findings.Where(x=>(FindingFilter.SelectedIndex==0 || x.Group==FindingFilter.SelectedIndex) &&
            $"{x.Title} {x.Description} {x.Id}".Contains(query,StringComparison.OrdinalIgnoreCase))
            .GroupBy(x=>x.Group).OrderBy(g=>g.Key))
        {
            Findings.Children.Add(new TextBlock{Text=$"{headings[group.Key]}  ·  {group.Count()}",
                FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,10)});
            foreach(var item in group.OrderBy(x=>x.Title))Card(item.Title,item.Description,item.ActionLabel,item.Open);
        }
        if(Findings.Children.Count==0)Findings.Children.Add(new TextBlock{
            Text=findings.Count==0?"Nenhum item para exibir nesta verificação.":"Nenhum resultado corresponde à busca e ao filtro.",
            Margin=new Thickness(0,12,0,16),TextWrapping=TextWrapping.Wrap});
    }
    void Card(string title,string description,string action,Action open)
    {
        var panel=new DockPanel();
        var button=new Button{Content=action,Style=(Style)FindResource("Primary"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16,0,0,0)};
        button.Click+=(_,_)=>open();
        DockPanel.SetDock(button,Dock.Right);panel.Children.Add(button);
        var labels=new StackPanel();
        labels.Children.Add(new TextBlock{Text=title,FontSize=17,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        labels.Children.Add(new TextBlock{Text=description,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,Margin=new Thickness(0,6,0,0)});
        panel.Children.Add(labels);
        Findings.Children.Add(new Border{Style=(Style)FindResource("Tile"),Child=panel,Margin=new Thickness(0,0,5,10)});
    }
}
