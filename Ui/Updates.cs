using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Ui;

public partial class MainWindow
{
    TabItem updatesTab=null!;
    readonly DataGrid offersGrid=new(){AutoGenerateColumns=false,IsReadOnly=true,SelectionMode=DataGridSelectionMode.Single,Height=190,HeadersVisibility=DataGridHeadersVisibility.Column};
    readonly TextBlock queryState=new(){Text="Escolha uma fonte para consultar.",TextWrapping=TextWrapping.Wrap};
    readonly TextBlock totals=new(){TextWrapping=TextWrapping.Wrap};
    readonly TextBlock offerDetail=new(){TextWrapping=TextWrapping.Wrap};
    readonly Button locate=new(){Content="Ver dispositivo",Padding=new Thickness(12,7,12,7)};
    readonly Button download=new(){Content="Baixar e indexar",Padding=new Thickness(12,7,12,7)};
    readonly Button cancelWait=new(){Content="Parar de esperar",IsEnabled=false};
    Offer[]? offers;
    string sourceStamp="";
    Task<Offer[]>? pendingSearch;
    CancellationTokenSource? waiting;
    bool importing;

    void UpdatesPage()
    {
        var p=Page("Atualizações","Drivers do Windows Update",
            "A consulta usa a fonte configurada no Windows. A versão no título é indicativa. Confira o INF em Resultados após indexar o pacote.");
        updatesTab=(TabItem)Pages.Items[Pages.Items.Count-1];
        var bar=Bar(p);
        Add(bar,new Button{Content="Consultar online",Padding=new Thickness(13,8,13,8)}).Click+=CheckOnline;
        Add(bar,new Button{Content="Consultar cache local",Padding=new Thickness(13,8,13,8)}).Click+=async (_,_)=>await SearchOffers(false);
        Add(bar,new Button{Content="Pesquisar vários dispositivos",Padding=new Thickness(13,8,13,8)}).Click+=OpenBatch;
        Add(bar,cancelWait).Click+=(_,_)=>waiting?.Cancel();
        Add(p,queryState); Add(p,totals);
        foreach(var (caption,path,width) in new[]{("Dispositivo","Name",235),("Instalada","Installed",120),("No título","Offered",125),("Data da oferta","Date",112),("ID","Match",135),("Avaliação","Assessment",190),("Fornecedor","Provider",160)})
            offersGrid.Columns.Add(new DataGridTextColumn{Header=caption,Binding=new Binding(path),Width=width});
        Add(p,offersGrid).SelectionChanged+=(_,_)=>ShowOffer();
        var actions=Bar(p);
        Add(actions,locate).Click+=(_,_)=>{
            if(offersGrid.SelectedItem is not UpdateRow {Device:Device device})return;
            Search.Clear();Filter.SelectedIndex=0;Pages.SelectedItem=DevicesTab;
            Rows.SelectedItem=device;Rows.ScrollIntoView(device);
        };
        Add(actions,download).Click+=ImportOffer;
        Add(p,offerDetail);
        if(!NativeAvailable)LabelLine(p,"Nesta versão, pacotes CAB exigem a compilação nativa para extração.");
        ShowOffer();
    }

    async void CheckOnline(object sender,RoutedEventArgs e)
    {
        Pages.SelectedItem=updatesTab;
        await SearchOffers(true);
    }
    async Task<bool> SearchOffers(bool online)
    {
        if(waiting!=null || busy)return false;
        if(importing || pendingSearch is {IsCompleted:false})
        {
            queryState.Text="Aguarde o Windows concluir a operação anterior e tente novamente.";
            return false;
        }
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        waiting=scope;cancelWait.IsEnabled=true;
        string source=online?"Windows Update online":"Cache local do Windows Update";
        queryState.Text="Consultando · "+source+"…";
        ShowOffer();
        try
        {
            pendingSearch=Task.Run(()=>WindowsUpdates.Search(online));
            offers=await pendingSearch.WaitAsync(TimeSpan.FromMinutes(3),scope.Token);
            sourceStamp=$"{source} · {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
            offersGrid.SelectedItem=null;
            RenderOffers();
            queryState.Text="Consulta concluída.";return true;
        }
        catch(Exception ex) when(ex is TimeoutException or OperationCanceledException)
        {
            queryState.Text="Espera encerrada. A consulta pode continuar no Windows. Os resultados anteriores foram mantidos.";
        }
        catch(Exception ex){queryState.Text=$"Falha na consulta ({ex.HResult:X8}) · {ex.Message} A lista não foi atualizada.";}
        finally{waiting=null;cancelWait.IsEnabled=false;ShowOffer();}
        return false;
    }

    void RenderOffers()
    {
        if(offers==null)return;
        var old=offersGrid.SelectedItem as UpdateRow;
        var rows=UpdateRow.Map(current?.Devices??[],offers);
        int devices=rows.Select(r=>r.Device?.InstanceId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count();
        int count=rows.DistinctBy(r=>(r.Offer.Id,r.Offer.Revision)).Count();
        totals.Text=sourceStamp+" · "+(count==0?"Nenhuma oferta nesta consulta. Outras fontes podem ter drivers disponíveis.":
            $"{count} oferta(s), {devices} dispositivo(s) associado(s), {rows.Count(r=>r.Device==null)} oferta(s) sem associação."+
            (current==null?" Aguardando inventário.":""));
        offersGrid.ItemsSource=rows;
        offersGrid.SelectedItem=rows.FirstOrDefault(r=>r.Offer==old?.Offer && r.Device?.InstanceId==old.Device?.InstanceId)??rows.FirstOrDefault();
        ShowOffer();
    }
    void ShowOffer()
    {
        var row=offersGrid.SelectedItem as UpdateRow;
        locate.IsEnabled=row?.Device!=null;
        download.IsEnabled=locate.IsEnabled && waiting==null && !importing;
        offerDetail.Text=row==null?"":$"{row.Offer.Title}\n{row.Provider} · {row.Offer.Hardware??"ID indisponível"} · {(row.Offer.Downloaded?"Em cache na consulta":"Sem download confirmado na consulta")}\n{row.Device?.InstanceId} {row.Device?.DriverDate:dd/MM/yyyy}\n{row.Offer.Id} · revisão {row.Offer.Revision}";
    }
    async void ImportOffer(object sender,RoutedEventArgs e)
    {
        if(busy || scanning){output.Text="Aguarde a operação atual.";return;}
        if(offersGrid.SelectedItem is not UpdateRow {Device:not null} row)return;
        if(!Ask($"Consultar online, baixar e indexar este pacote no catálogo local?\n{row.Offer.Title}\nNenhum driver será instalado."))return;
        busy=importing=true;ShowOffer();
        try
        {
            output.Text="Obtendo o pacote pelo Windows Update…";
            var reports=await Task.Run(()=>IsolatedImport.Wua(row.Offer));
            await CompareImported(row.Device.InstanceId,reports);
        }
        catch(Exception ex){output.Text="Falha ao importar · "+ex.Message;DriverDialog.Failure(this,row.Name,"Importação do driver",ex);}
        finally{busy=importing=false;ShowOffer();}
    }
}
