using Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;

namespace Ui;

public partial class MainWindow
{
    CancellationTokenSource? vendorWait;
    VendorResult[] vendors=[];
    readonly StackPanel vendorPanel=new();
    readonly Expander vendorBox=new(){Header="Fabricantes · busca por modelo e hardware"};
    void AddVendorPanel(Panel page)
    {
        Add(page,vendorBox);
        var panel=new StackPanel();
        vendorBox.Content=panel;
        LabelLine(panel,"A consulta online usa modelo, produto e sistema. O cache vale 24 horas. O download de pacotes exige uma ação separada.");
        ButtonFor(Bar(panel),"Consultar fabricantes online",async ()=>{
            if(scanning)return "Aguarde o fim do SCAN.";
            var scan=current??throw new InvalidOperationException("Aguarde o inventário dos dispositivos.");
            var results=await Task.Run(()=>VendorCatalog.Search(VendorCatalog.Plan(scan.Devices.ToArray(),scan.Host),scan.Host,true,stop.Token));
            vendorPanel.Children.Clear();
            foreach(var item in results)VendorCard(item);
            return $"{results.Length} fontes · {results.Sum(r=>r.Rows.Length)} versões · {results.Count(r=>r.Failed)} consultas incompletas.";
        });
        panel.Children.Add(vendorPanel);
    }
    void ShowVendor(VendorResult result)
    {
        Navigate("Fontes");
        vendorBox.IsExpanded=true;
        vendorPanel.Children.Clear();
        VendorCard(result);
        vendorBox.BringIntoView();
    }
    void VendorCard(VendorResult result)
    {
        var s=result.Source;
        var card=new StackPanel();
        Add(vendorPanel,new Border{Style=(Style)FindResource("Tile"),Child=card});
        Add(card,new TextBlock{Text=s.Vendor+" · "+s.Product,FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        LabelLine(card,result.Status);
        if(s.Kind!="acer" && s.Devices.Length>0)
            LabelLine(card,string.Join("\n",s.Devices.DistinctBy(d=>d.Name).Take(4).Select(d=>d.Name+" · instalada "+(d.DriverVersion??"desconhecida"))));
        var bar=Bar(card);
        Local(bar,"Abrir portal oficial",()=>Open(s.Portal));
        if(result.Rows.Length==0)return;
        LabelLine(card,"Versões publicadas para revisão. Apenas a comparação do INF pode confirmar se o pacote se aplica ao dispositivo.");
        foreach(var row in result.Rows)
        {
            var line=Bar(card);
            Add(line,new TextBlock{Text=$"{row.Component}   ·   {row.Version}   ·   {row.Date}",VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
            if(s.Kind=="nv" && row.Details is string details && Regex.IsMatch(details,@"\Ahttps://www\.nvidia\.com/en-us/drivers/details/[0-9]+/\z"))
                Local(line,"Ver versão",()=>Open(details));
            if(s.Kind=="acer" && VendorCatalog.AcerZip(row.Zip) && row.Zip is string zip)
                ButtonFor(line,"Baixar e comparar ZIP",async ()=>{
                    if(!NativeAvailable)return "A comparação requer a versão nativa.";
                    if(!Ask($"Baixar {row.Component} {row.Version} de global-download.acer.com e analisar os arquivos INF? Nenhum instalador será executado."))return "Cancelado.";
                    var scan=current??throw new InvalidOperationException("Refaça o inventário.");
                    var report=await VendorCatalog.ImportAcer(zip,stop.Token);
                    var preference=prefs.Order;
                    var options=await Task.Run(()=>{
                        var view=Catalog.Read();
                        var targets=view.Targets.Where(t=>string.Equals(t.Hash,report.Hash,StringComparison.OrdinalIgnoreCase)).ToArray();
                        return scan.Devices.Where(d=>d.Presence==Presence.Present)
                            .SelectMany(d=>Matching.Rank(MatchRequest.From(d,scan.Host,preference),targets,view.Revocations,DateTimeOffset.UtcNow)
                                .Select(c=>new Option(d,c))).ToArray();
                    });
                    options=options.Where(o=>!prefs.Ignored.Any(i=>i.Applies(o.Device,o.Match.Target))).ToArray();
                    choices.ItemsSource=options;
                    choices.SelectedIndex=options.Length==0?-1:0;
                    if(options.Length>0)Navigate("Resultados");
                    return $"{options.Length} correspondências para revisão. Nenhum driver instalado.\n"+ReportImport([report]);
                });
        }
        static string Open(string url)
        {
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
            return "Página oficial aberta. Confira o sistema e o modelo antes de baixar.";
        }
    }
}
