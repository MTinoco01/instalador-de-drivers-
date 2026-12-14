using Core;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Ui;
public partial class MainWindow
{
    static async Task<string[]> Duplicates(CacheFile[] files,CancellationToken token)
    {
        var hashes=new Dictionary<string,List<string>>();
        long read=0;
        bool limit=false;
        foreach(var f in files.Where(x=>x.Bytes>=1048576).GroupBy(x=>x.Bytes).Where(g=>g.Count()>1).SelectMany(g=>g)){
            token.ThrowIfCancellationRequested();
            if(f.Bytes>8L*1073741824-read){limit=true;continue;}
            try{
                Archives.Ordinary(f.Path);
                await using var stream=new FileStream(f.Path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
                if(stream.Length!=f.Bytes)continue;
                read+=f.Bytes;
                string hash=Convert.ToHexString(await SHA256.HashDataAsync(stream,token));
                if(!hashes.TryGetValue(hash,out var group))hashes[hash]=group=[];
                group.Add(f.Path);
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
        var result=hashes.Values.Where(g=>g.Count>1).Take(50).Select(g=>string.Join("\n",g)).ToList();
        if(result.Count==0)result.Add("Nenhuma cópia idêntica entre os arquivos comparados.");
        if(limit)result.Add("Alguns arquivos excederam o limite de leitura de 8 GiB.");
        return result.ToArray();
    }
    void StorageReview(Panel page,List<CacheRoot> roots)
    {
        var panel=new StackPanel();
        Add(page,new Expander{Header="Analisar armazenamento sem excluir",Content=panel});
        LabelLine(panel,"Escolha uma pasta local. Até 50 mil arquivos em seis níveis. Duplicados a partir de 1 MiB, conferidos por SHA-256.");
        var bar=Bar(panel);
        var view=Add(panel,new StackPanel());
        var results=Add(panel,new ListBox{MaxHeight=225});
        CancellationTokenSource? pending=null;
        var cancel=Add(bar,new Button{Content="Interromper",IsEnabled=false});
        cancel.Click+=(_,_)=>pending?.Cancel();
        foreach(bool copies in new[]{false,true})ButtonFor(bar,copies?"Buscar duplicados":"Maiores pastas e instaladores",async ()=>{
            var dialog=new OpenFolderDialog();
            if(dialog.ShowDialog()!=true)return "Cancelado.";
            string folder=dialog.FolderName;
            if(folder.StartsWith(@"\\")||new DriveInfo(folder).DriveType!=DriveType.Fixed)return "Selecione uma pasta em disco local.";
            using var run=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            pending=run;cancel.IsEnabled=true;view.Children.Clear();results.ItemsSource=null;
            try{
                var files=await Task.Run(()=>ScanCache(new("Consulta",folder,"*",0,true),run.Token));
                run.Token.ThrowIfCancellationRequested();
                if(copies)results.ItemsSource=await Task.Run(()=>Duplicates(files,run.Token));
                else{
                    var groups=files.GroupBy(f=>Path.GetRelativePath(folder,f.Path).Split('\\') is {Length:>1} parts?parts[0]:"Arquivos da raiz")
                        .Select(g=>new{g.Key,Bytes=g.Sum(f=>f.Bytes)}).OrderByDescending(g=>g.Bytes).Take(8);
                    long total=files.Sum(x=>x.Bytes);
                    foreach(var group in groups){
                        LabelLine(view,$"{group.Key}    {group.Bytes/1048576d:F1} MiB");
                        Add(view,new ProgressBar{Height=6,Maximum=Math.Max(1,total),Value=group.Bytes});
                    }
                    results.ItemsSource=files.Where(x=>Path.GetExtension(x.Path).ToLowerInvariant() is ".msi" or ".msix" or ".exe" or ".cab")
                        .OrderByDescending(x=>x.Bytes).Take(30).Select(x=>$"{x.Bytes/1048576d:F1} MiB    {x.Path}").ToArray();
                }
                return $"{files.Length} arquivos examinados. Executáveis e pacotes podem estar em uso.";
            }catch(OperationCanceledException){return "Consulta interrompida.";}
            finally{pending=null;cancel.IsEnabled=false;}
        });
        Local(bar,"Aplicativos instalados",()=>{
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true});
            return "Revise as datas e tamanhos no Windows antes de desinstalar.";
        });
        Local(bar,"Jogos sem sessão recente",()=>{
            view.Children.Clear();
            var cutoff=DateTimeOffset.Now.AddDays(-30);
            results.ItemsSource=library.Select(g=>new{Game=g,Last=gaming.History.LastOrDefault(r=>r.Title==g.Title)})
                .Where(x=>x.Last==null||x.Last.Start<cutoff)
                .Select(x=>x.Game.Title+"    "+(x.Last==null?"Sem registro":x.Last.Start.LocalDateTime.ToString("d"))).ToArray();
            return "Confira a Central de jogos primeiro. Considera só as partidas registradas pelo Booster nos últimos 30 dias.";
        });
        var schedule=Add(panel,new CheckBox{Content="Revisar temporários semanalmente com o programa aberto e avisar antes de limpar",IsChecked=gaming.Weekly});
        schedule.Click+=(_,_)=>{
            gaming.Weekly=schedule.IsChecked==true;
            try{saveGaming();}catch(Exception ex){output.Text=ex.Message;}
        };
        bool checking=false;
        DateTime due=DateTime.UtcNow.AddSeconds(20);
        timer.Tick+=async (_,_)=>{
            if(checking||!gaming.Weekly||DateTime.UtcNow<due||GameBoost.Pending||busy)return;
            due=DateTime.UtcNow.AddHours(1);
            if(DateTime.UtcNow-gaming.Reviewed<TimeSpan.FromDays(7))return;
            checking=true;
            try{
                var items=await Task.Run(()=>ScanCache(roots[0],stop.Token));
                if(stop.IsCancellationRequested)return;
                gaming.Reviewed=DateTime.UtcNow;saveGaming();
                output.Text=$"Revisão semanal    {items.Sum(x=>x.Bytes)/1048576d:F1} MiB temporários. Confira a prévia em Saúde.";
            }catch(Exception ex){output.Text=ex.Message;}finally{checking=false;}
        };
    }
}
