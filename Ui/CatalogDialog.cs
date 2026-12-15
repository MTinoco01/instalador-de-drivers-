using Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Ui;

public partial class MainWindow
{
    void OpenCatalog(object sender,RoutedEventArgs e)
    {
        if(Rows.SelectedItem is not Device d){output.Text="Selecione um dispositivo na aba Dispositivos.";return;}
        var keys=d.HardwareIds.Where(Matching.ValidId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var panel=new StackPanel{Margin=new Thickness(20)};
        var dialog=new Window{Owner=this,Title="Microsoft Update Catalog",Width=850,Height=660,
            MaxHeight=SystemParameters.WorkArea.Height,MaxWidth=SystemParameters.WorkArea.Width,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        Add(panel,new TextBlock{Text=d.Name,FontSize=22,TextWrapping=TextWrapping.Wrap});
        LabelLine(panel,$"Instalado · {d.DriverVersion??"versão desconhecida"}   {d.DriverDate:dd/MM/yyyy}   {d.Provider}\nA pesquisa envia à Microsoft os IDs de hardware escolhidos. Cada consulta lê a primeira página. Confira arquitetura, versão e compatibilidade no INF.");
        var ids=Add(panel,new ComboBox{ItemsSource=keys,SelectedIndex=keys.Length>0?0:-1});
        Button ActionButton(Panel parent,string name)=>Add(parent,new Button{Content=name,Padding=new Thickness(12,7,12,7)});
        var bar=Bar(panel);
        var one=ActionButton(bar,"Pesquisar este ID");
        var all=ActionButton(bar,$"Pesquisar todos ({keys.Length})");
        var web=ActionButton(bar,"Pesquisar no navegador");
        var cancel=ActionButton(bar,"Cancelar busca");
        var state=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap,Text=keys.Length==0?"O dispositivo não informou IDs de hardware.":"Selecione um ID ou pesquise todos os IDs deste dispositivo."});
        var list=Add(panel,new ListBox{Height=170,DisplayMemberPath="Title"});
        var commands=Bar(panel);
        var details=ActionButton(commands,"Detalhes na Microsoft");
        var get=ActionButton(commands,"Baixar CAB e indexar");
        var info=Add(panel,new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=135,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        if(!NativeAvailable)LabelLine(panel,"A extração de CAB exige a versão nativa. Você pode consultar os detalhes oficiais de cada pacote.");
        CancellationTokenSource? search=null;
        bool downloading=false;
        void Controls()
        {
            bool idle=search==null && !downloading;
            ids.IsEnabled=one.IsEnabled=web.IsEnabled=idle && keys.Length>0;
            all.IsEnabled=idle && keys.Length>1;
            cancel.IsEnabled=search!=null;
            list.IsEnabled=idle;
            details.IsEnabled=idle && list.SelectedItem is CatalogCandidate;
            get.IsEnabled=details.IsEnabled && NativeAvailable && !busy;
        }
        void Browse(string url)
        {
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
            catch(Exception ex){state.Text=ex.Message;}
        }
        web.Click+=(_,_)=>Browse(MicrosoftCatalog.SearchUrl((string)ids.SelectedItem));
        details.Click+=(_,_)=>Browse(MicrosoftCatalog.DetailsUrl(Pick<CatalogCandidate>(list).Id));
        ids.SelectionChanged+=(_,_)=>{list.ItemsSource=null;state.Text="Pronto para pesquisar.";Controls();};
        list.SelectionChanged+=(_,_)=>{
            info.Text=list.SelectedItem is CatalogCandidate c?$"{c.Title}\n{c.Id}\nIDs consultados que retornaram o pacote\n"+string.Join("\n",c.MatchedIds):"";
            Controls();
        };
        async Task Run(string[] selected)
        {
            if(search!=null || downloading)return;
            if(selected.Length>1 && !Ask("Consultar estes IDs na Microsoft?\n"+string.Join("\n",selected)))return;
            using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            search=scope;list.ItemsSource=null;Controls();
            var progress=new Progress<string>(s=>{if(search==scope)state.Text=s;});
            try
            {
                var result=await Task.Run(()=>CatalogLookup.Search(selected,progress,scope.Token));
                list.ItemsSource=result.Packages;
                list.SelectedIndex=result.Packages.Length>0?0:-1;
                int errors=result.Failures.Length;
                state.Text=errors==result.Queries?"A consulta falhou. Tente pesquisar no navegador.":
                    $"{result.Packages.Length} pacote(s) nas páginas consultadas. "+(errors>0?"Resultados parciais.":"");
                if(errors>0)state.Text+="\n"+string.Join("\n",result.Failures);
            }
            catch(OperationCanceledException){state.Text="Pesquisa cancelada.";}
            catch(Exception ex){state.Text="Falha na pesquisa · "+ex.Message;}
            finally{search=null;Controls();}
        }
        one.Click+=async (_,_)=>await Run([(string)ids.SelectedItem]);
        all.Click+=async (_,_)=>await Run(keys);
        cancel.Click+=(_,_)=>search?.Cancel();
        dialog.Closing+=(_,args)=>{if(downloading){args.Cancel=true;state.Text="Aguarde a conclusão da importação.";return;}search?.Cancel();};
        get.Click+=async (_,_)=>{
            if(busy || list.SelectedItem is not CatalogCandidate c || !Ask("Baixar e indexar sem instalar?\n"+c.Title))return;
            busy=downloading=true;Controls();state.Text="Baixando e indexando…";
            try{state.Text=ReportImport(await Task.Run(()=>IsolatedImport.CatalogUpdate(c.Id,stop.Token)))+"\nConsulte Resultados para avaliar o INF.";}
            catch(Exception ex){state.Text="Falha na importação · "+ex.Message;DriverDialog.Failure(dialog,d.Name,"Importação do driver",ex);}
            finally{busy=downloading=false;Controls();}
        };
        Controls();
        Appearance.Frame(dialog);
        dialog.ShowDialog();
    }
}
