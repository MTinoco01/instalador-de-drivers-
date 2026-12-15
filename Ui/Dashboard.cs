using Core;
using System.Windows;
using System.Windows.Controls;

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
            ["Backups"]="\uE777",["Dispositivos do PC"]="\uE90F",["Game Boost"]="\uE7FC",["Saúde"]="\uEB51",["Notificações"]="\uE7ED",["Configurações"]="\uE713"};
        foreach(TabItem tab in Pages.Items)
        {
            var name=tab.Header.ToString()!;
            tab.Tag=icons.GetValueOrDefault(name,"\uE8FD");
            if(name is "Dispositivos" or "Atualizações" or "Resultados" or "Fontes")
                tab.Visibility=Visibility.Collapsed;
            tab.ToolTip=tab==Home?"Drivers":name;
            ToolTipService.SetPlacement(tab,System.Windows.Controls.Primitives.PlacementMode.Right);
            ToolTipService.SetInitialShowDelay(tab,150);
            System.Windows.Automation.AutomationProperties.SetName(tab,tab==Home?"Drivers":name);
        }
        output.Visibility=Visibility.Collapsed;
        output.TextChanged+=(_,_)=>{
            if(Pages.SelectedItem is TabItem {Header:"Game Boost"})
                output.Visibility=output.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        };
        Pages.SelectionChanged+=async (_,e)=>{
            if(e.OriginalSource!=Pages)return;
            FadePage();
            if(Pages.SelectedItem==notifications){output.Visibility=Visibility.Collapsed;DrawFeed();return;}
            output.Visibility=Pages.SelectedItem==Home?Visibility.Collapsed:Visibility.Visible;
            if(Pages.SelectedItem is TabItem {Header:"Game Boost"})
            {
                output.Text=GameBoost.Pending?"Use Restaurar sessão para desfazer os ajustes.":"";
                if(!GameBoost.Pending)output.Visibility=Visibility.Collapsed;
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
    void StopSearch(object sender,RoutedEventArgs e)
    {
        vendorWait?.Cancel();
        catalogWait?.Cancel();
        waiting?.Cancel();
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
        if(scanning || running || busy || waiting!=null || importing){
            ScanHint.Text="Aguarde a operação atual e tente novamente.";return;
        }
        scanning=true;ScanProgress.Visibility=Visibility.Visible;
        transfers.Clear();
        bool online=Online.IsChecked==true;
        ScanButton.IsEnabled=Online.IsEnabled=Rescan.IsEnabled=false;
        ScanLabel.Text="...";
        Welcome.Text="Verificando seu computador";
        ScanHint.Text="Lendo dispositivos e versões instaladas.";
        StartPanel.Visibility=Visibility.Visible;
        Dashboard.Visibility=Visibility.Collapsed;
        try
        {
            var before=current;
            await Refresh(current==null);
            if(current==null || current==before || Status.Text.StartsWith("Varredura incompleta")){
                Welcome.Text="Não foi possível concluir a leitura";ScanHint.Text=Status.Text;return;
            }
            var scan=current;
            var devices=scan.Devices.Where(d=>d.Presence==Presence.Present).ToArray();
            var notes=new List<string>();
            bool partial=scan.ErrorCount!=0;
            if(partial)notes.Add($"Ocorrências de leitura no inventário · {scan.ErrorCount}.");
            ScanHint.Text=$"Comparando {devices.Length} dispositivos com o catálogo local.";
            discovered=[];
            vendors=[];
            vendorPanel.Children.Clear();
            scanOffers=[];
            scanLocal=[];
            scanOnline=online;
            FindingSearch.Clear();
            FindingFilter.SelectedIndex=0;
            try{scanLocal=await ReadLocal(scan,devices);}
            catch(Exception ex){partial=true;notes.Add("Catálogo local indisponível. "+ex.Message);}
            if(stop.IsCancellationRequested)return;
            ScanNotes.Text="Busca em andamento.";
            ShowDrivers(devices,true);
            using var vendorStop=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            vendorWait=vendorStop;
            var vendorTask=Task.Run(()=>VendorCatalog.Search(VendorCatalog.Plan(devices,scan.Host),scan.Host,online,vendorStop.Token));
            ScanHint.Text=online?"Consultando o Windows Update online.":"Consultando o cache do Windows Update.";
            StopWaiting.Visibility=Visibility.Visible;
            Rescan.Visibility=Visibility.Collapsed;
            var windowsTask=SearchOffers(online);
            var catalogTask=Discover(devices,online,notes);
            bool fresh=await windowsTask;
            if(stop.IsCancellationRequested)return;
            if(!fresh){partial=true;notes.Add("Windows Update sem resposta nova. "+queryState.Text);}
            else scanOffers=offers??[];
            ShowDrivers(devices,true);
            try{if(!await catalogTask)partial=true;}
            catch(Exception ex){partial=true;notes.Add("Catálogo Microsoft indisponível. "+ex.Message);}
            if(stop.IsCancellationRequested)return;
            ScanHint.Text="Organizando catálogos dos fabricantes.";
            try{
                vendors=await vendorTask;
                if(stop.IsCancellationRequested)return;
                foreach(var item in vendors)VendorCard(item);
                var failures=vendors.Where(v=>v.Failed).Select(v=>v.Source.Vendor).Distinct().ToArray();
                if(failures.Length>0){partial=true;notes.Add("Consulta incompleta em "+string.Join(", ",failures)+".");}
                if(vendors.Length>0)notes.Add($"Fabricantes · {vendors.Sum(v=>v.Rows.Length)} versões comerciais em Configurações | Ferramentas de drivers | Fontes. A numeração comercial pode diferir da versão do driver.");
            }
            catch(Exception ex){partial=true;notes.Add("Fabricantes · "+ex.Message);}
            scanPartial=partial || vendorStop.IsCancellationRequested;
            ScanNotes.Text=string.Join("\n",notes.Prepend($"Catálogo local · {scanLocal.Length} correspondências. Windows Update · {scanOffers.Length} ofertas."));
            ShowDrivers(devices,false);
            if(!vendorStop.IsCancellationRequested){
                gaming.LastScan=DateTimeOffset.Now;gaming.LastPartial=scanPartial;ScanTime();
                try{saveGaming();}catch(Exception ex){LogFailure("Horário da verificação",ex);}
            }
            Notify(ResultTitle.Text+" | "+Coverage.Text);
            ScanHint.Text=vendorStop.IsCancellationRequested?"Busca interrompida. Os resultados parciais foram mantidos.":
                ScanSummary();
        }
        catch(Exception ex){
            Welcome.Text="Verificação interrompida";
            ScanHint.Text="Verificação incompleta. "+Explain(ex);
            if(Dashboard.Visibility==Visibility.Visible){ResultTitle.Text="Busca interrompida";ScanNotes.Text=ex.Message;}
        }
        finally{
            ScanProgress.Visibility=Visibility.Collapsed;
            vendorWait=null;scanning=false;ScanLabel.Text="SCAN";
            ScanButton.IsEnabled=Online.IsEnabled=Rescan.IsEnabled=true;
            StopWaiting.Visibility=Visibility.Collapsed;
            Rescan.Visibility=Visibility.Visible;
            Findings.IsEnabled=true;
        }
    }
}
