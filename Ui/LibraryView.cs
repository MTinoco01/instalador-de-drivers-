using Core;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace Ui;
public partial class MainWindow
{
    static BitmapImage? LocalCover(string? path){
        if(string.IsNullOrEmpty(path)||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!File.Exists(path))return null;
        try{
            if(new FileInfo(path).Length>12*1024*1024)return null;
            var image=new BitmapImage();
            using var file=File.OpenRead(path);
            image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=220;
            image.StreamSource=file;image.EndInit();image.Freeze();return image;
        }catch(Exception){return null;}
    }
    static string GameSummary(GameData data,GameEntry game)
    {
        var sessions=data.History.Where(h=>h.Title==game.Title).ToArray();
        var last=sessions.LastOrDefault();
        var duration=TimeSpan.FromSeconds(sessions.Sum(s=>(long)s.Seconds));
        var recommended=last?.Thermal==true||last?.GpuPeak>=85||last?.CpuPeak>=90?"Equilibrado":"Inteligente";
        return (data.Favorites.Contains(game.Path)?"★  ":"")+game.Title+"\n"+game.Store+
            $"    {sessions.Length} partidas    {(int)duration.TotalHours}h {duration.Minutes}min"+
            (last?.Average>0?$"    Última média {last.Average:F0} FPS":"")+
            "\nPerfil sugerido    "+recommended+(last==null?"":"\n"+SessionAnalysis.Advice(last));
    }
    static bool IsGameExe(string path,GameEntry game)=>Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
        path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&game.Matches(Path.GetFullPath(path))&&File.Exists(path);
}
