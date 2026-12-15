using Core;
using Microsoft.Win32;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Ui;

public partial class MainWindow
{
    readonly Dictionary<string,CatalogPage> batchPages=new(StringComparer.OrdinalIgnoreCase);
    sealed record BatchChoice(Device Device)
    {
        public string Label=>$"{Device.Name}   ·   {Device.DriverVersion??"sem versão"}   ·   {Device.Diagnosis}";
    }

    void OpenBatch(object sender,RoutedEventArgs e)=>ShowBatch(null);
    void ShowBatch(string? instance)
    {
        if(scanning){output.Text="Aguarde o fim do SCAN.";return;}
        if(current is not Snapshot snapshot){output.Text="Aguarde o inventário.";return;}
        var devices=snapshot.Devices.Where(d=>d.Presence==Presence.Present).ToArray();
        var choices=devices.Where(d=>d.HardwareIds.Any(Matching.ValidId)).OrderByDescending(d=>d.ActiveProblem.HasValue)
            .ThenBy(d=>d.Name).Select(d=>new BatchChoice(d)).ToArray();
        LoadPages(BatchCatalog.Plan(devices,true));
        var panel=new StackPanel{Margin=new Thickness(18)};
        var dialog=new Window{Title="Pesquisa em lote · Microsoft Update Catalog",Owner=this,Width=990,Height=810,
            MaxWidth=SystemParameters.WorkArea.Width,MaxHeight=SystemParameters.WorkArea.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        Add(panel,new TextBlock{Text="Pesquisar drivers por dispositivo",FontSize=24,FontWeight=FontWeights.SemiBold});
        LabelLine(panel,$"{devices.Length} presentes · {devices.Length-choices.Length} sem ID pesquisável. A consulta envia os IDs selecionados à Microsoft e lê a primeira página por ID. Cada pacote precisa de conferência pelo INF.");
        Button Btn(Panel p,string label)=>Add(p,new Button{Content=label,Padding=new Thickness(11,6,11,6)});
        var options=Bar(panel);
        var filter=Add(options,new ComboBox{ItemsSource=new[]{"Todos os presentes","Com problema PnP","Sem INF instalado"},SelectedIndex=0,Padding=new Thickness(6)});
        var select=Btn(options,"Selecionar todos");
        var clear=Btn(options,"Limpar seleção");
        var allIds=Add(options,new CheckBox{Content="Consultar todos os IDs de cada dispositivo",VerticalAlignment=VerticalAlignment.Center});
        var list=Add(panel,new ListBox{Height=116,SelectionMode=SelectionMode.Multiple,DisplayMemberPath="Label"});
        var preview=Add(panel,new Expander{Header="Conferir IDs"});
        var ids=new TextBox{IsReadOnly=true,MaxHeight=115,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};
        preview.Content=ids;
        var commands=Bar(panel);
        var run=Btn(commands,"Pesquisar pendentes e falhas");
        var refresh=Btn(commands,"Consultar novamente");
        var cancel=Btn(commands,"Cancelar");
        var save=Btn(commands,"Salvar relatório JSON");
        var progress=Add(panel,new ProgressBar{Height=7});
        var summary=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var status=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap,Text="Selecione os dispositivos. A busca usa o primeiro ID de cada um por padrão."});
        var grid=Add(panel,new DataGrid{Height=190,AutoGenerateColumns=false,IsReadOnly=true,SelectionMode=DataGridSelectionMode.Single,HeadersVisibility=DataGridHeadersVisibility.Column});
        foreach(var (caption,path,width) in new[]{("Dispositivo","Device",220),("Instalada","Installed",130),("Situação","Status",130),("Pacote no catálogo","Title",410)})
            grid.Columns.Add(new DataGridTextColumn{Header=caption,Binding=new Binding(path),Width=width});
        var actions=Bar(panel);
        var details=Btn(actions,"Abrir na Microsoft");
        var locate=Btn(actions,"Ver dispositivo");
        var import=Btn(actions,"Baixar CAB e indexar");
        var info=Add(panel,new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=86,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        if(!NativeAvailable)LabelLine(panel,"A extração de CAB exige a compilação nativa. A pesquisa e o relatório funcionam no modo gerenciado.");
        CatalogQuery[] plan=[];
        CancellationTokenSource? active=null;
        bool importingBatch=false;
        bool Idle()=>active==null && !importingBatch;
        bool Pending(CatalogQuery q)=>!batchPages.TryGetValue(q.Hardware,out var page)||page.Error!=null;
        void Detail()
        {
            var row=grid.SelectedItem as CatalogLine;
            details.IsEnabled=locate.IsEnabled=Idle() && row!=null;
            import.IsEnabled=Idle() && row?.Package!=null && NativeAvailable && !busy;
            info.Text=row==null?"":row.Instance+"\n"+row.Title+"\n"+string.Join("\n",row.Hardware.Select(id=>
                batchPages.TryGetValue(id,out var page)?$"{page.CheckedUtc.ToLocalTime():dd/MM HH:mm:ss} · {page.Error??id}":id));
        }
        void Render()
        {
            var old=grid.SelectedItem as CatalogLine;
            var rows=BatchCatalog.Lines(plan,batchPages);
            var pages=plan.Where(q=>batchPages.ContainsKey(q.Hardware)).Select(q=>batchPages[q.Hardware]).ToArray();
            int failures=pages.Count(p=>p.Error!=null);
            int packages=pages.SelectMany(p=>p.Packages).DistinctBy(h=>h.Id).Count();
            summary.Text=$"{list.SelectedItems.Count} dispositivo(s) · {plan.Length} IDs únicos · {pages.Length-failures} consultas concluídas · {failures} falhas · {plan.Length-pages.Length} pendentes · {packages} pacotes distintos. Consultas concluídas ficam em cache por até 24 horas.";
            progress.Maximum=Math.Max(1,plan.Length);progress.Value=pages.Length;
            options.IsEnabled=list.IsEnabled=Idle();
            run.IsEnabled=Idle() && plan.Any(Pending);
            refresh.IsEnabled=Idle() && plan.Length>0;
            cancel.IsEnabled=active!=null;
            save.IsEnabled=Idle() && plan.Length>0;
            grid.ItemsSource=rows;
            grid.SelectedItem=rows.FirstOrDefault(x=>x.Instance==old?.Instance && x.Package==old.Package && x.Status==old.Status)??rows.FirstOrDefault();
            Detail();
        }
        void Plan()
        {
            plan=BatchCatalog.Plan(list.SelectedItems.Cast<BatchChoice>().Select(x=>x.Device),allIds.IsChecked==true);
            preview.Header=$"Conferir os {plan.Length} IDs de hardware selecionados";
            ids.Text=string.Join(Environment.NewLine,plan.Select(q=>q.Hardware));
            status.Text="Pronto para consultar. Você pode cancelar e continuar depois nesta sessão.";
            Render();
        }
        void FilterChoices()
        {
            list.ItemsSource=choices.Where(x=>filter.SelectedIndex switch{
                1=>x.Device.ActiveProblem.HasValue,2=>string.IsNullOrWhiteSpace(x.Device.InfPath),_=>true}).ToArray();
            list.SelectAll();Plan();
        }
        async Task SearchBatch(bool repeat)
        {
            if(!Idle())return;
            var work=plan.Where(q=>repeat || Pending(q)).ToArray();
            if(work.Length==0 || !Ask($"Enviar {work.Length} ID(s) de hardware ao Microsoft Update Catalog?\nA lista pode ser conferida antes da pesquisa. Nenhum pacote será baixado ou instalado."))return;
            using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            active=scope;Render();
            int done=0;
            status.Text=$"Consultando 1 de {work.Length}…";
            try
            {
                await BatchCatalog.Scan(work,page=>{
                    batchPages[page.Hardware]=page;done++;
                    if(page.Error==null)DiscoveryCache.Save(Storage.UserRoot,page,DateTimeOffset.UtcNow);
                    status.Text=$"{done} de {work.Length} consultas processadas · {page.Hardware}";
                    Render();
                },scope.Token);
                status.Text=done<work.Length?"Pausa após três falhas consecutivas. Confira a conexão e retome as pendências.":
                    "Pesquisa encerrada. Confira as falhas e as datas antes de avaliar os pacotes.";
            }
            catch(OperationCanceledException){status.Text="Pesquisa cancelada. Os resultados obtidos foram preservados.";}
            catch(Exception ex){status.Text="Pesquisa interrompida · "+ex.Message;}
            finally{active=null;Render();}
        }
        filter.SelectionChanged+=(_,_)=>FilterChoices();
        list.SelectionChanged+=(_,_)=>Plan();
        select.Click+=(_,_)=>list.SelectAll();clear.Click+=(_,_)=>list.UnselectAll();
        allIds.Checked+=(_,_)=>Plan();allIds.Unchecked+=(_,_)=>Plan();
        grid.SelectionChanged+=(_,_)=>Detail();
        run.Click+=async (_,_)=>await SearchBatch(false);
        refresh.Click+=async (_,_)=>await SearchBatch(true);
        cancel.Click+=(_,_)=>active?.Cancel();
        details.Click+=(_,_)=>{
            var row=Pick<CatalogLine>(grid);
            string url=row.Package is Guid id?MicrosoftCatalog.DetailsUrl(id):MicrosoftCatalog.SearchUrl(row.Hardware[0]);
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){status.Text=ex.Message;}
        };
        locate.Click+=(_,_)=>{
            var key=Pick<CatalogLine>(grid).Instance;
            var d=current?.Devices.FirstOrDefault(x=>StringComparer.OrdinalIgnoreCase.Equals(x.InstanceId,key));
            if(d==null){status.Text="O dispositivo saiu do inventário.";return;}
            dialog.Close();Search.Clear();Filter.SelectedIndex=0;Pages.SelectedItem=DevicesTab;Rows.SelectedItem=d;Rows.ScrollIntoView(d);
        };
        save.Click+=(_,_)=>{
            var picker=new SaveFileDialog{Filter="Relatório JSON|*.json",FileName="Pesquisa-drivers.json",DefaultExt=".json"};
            if(picker.ShowDialog(dialog)!=true)return;
            try
            {
                var report=new{createdUtc=DateTimeOffset.UtcNow,snapshot.Generation,source="Microsoft Update Catalog",firstPageOnly=true,
                    compatibilityVerified=false,plan,pages=plan.Where(q=>batchPages.ContainsKey(q.Hardware)).Select(q=>batchPages[q.Hardware]),
                    results=BatchCatalog.Lines(plan,batchPages)};
                Manifests.Atomic(picker.FileName,JsonSerializer.SerializeToUtf8Bytes(report,pretty));
                status.Text="Relatório salvo com os identificadores dos dispositivos. Revise antes de compartilhar.";
            }
            catch(Exception ex){status.Text=ex.Message;}
        };
        import.Click+=async (_,_)=>{
            if(!Idle() || busy || grid.SelectedItem is not CatalogLine {Package:Guid id} row || !Ask("Baixar e indexar sem instalar?\n"+row.Title))return;
            importingBatch=busy=true;Render();status.Text="Importando…";
            try{
                var reports=await Task.Run(()=>IsolatedImport.CatalogUpdate(id,stop.Token));
                await CompareImported(row.Instance,reports);
                importingBatch=false;
                dialog.Close();
            }
            catch(Exception ex){status.Text=ex.Message;DriverDialog.Failure(dialog,row.Device,"Importação do driver",ex);}
            finally{importingBatch=busy=false;Render();}
        };
        dialog.Closing+=(_,args)=>{if(importingBatch){args.Cancel=true;return;}active?.Cancel();};
        FilterChoices();
        if(instance!=null){
            list.UnselectAll();
            list.SelectedItem=choices.FirstOrDefault(x=>x.Device.InstanceId.Equals(instance,StringComparison.OrdinalIgnoreCase));
            Plan();
        }
        Appearance.Frame(dialog);
        dialog.ShowDialog();
    }
}
