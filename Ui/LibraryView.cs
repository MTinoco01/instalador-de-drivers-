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
    string GameSummary(GameData data,GameEntry game)
    {
        var sessions=data.History.Where(h=>Autopilot.Matches(h,game)).ToArray();
        var last=sessions.LastOrDefault();
        var duration=TimeSpan.FromSeconds(sessions.Sum(s=>(long)s.Seconds));
        int target=data.Targets.GetValueOrDefault(game.Path,60);
        var choice=Autopilot.Choose(sessions,game,profileNames,target);
        var recommended=profileNames[choice.Mode]+"    "+choice.Reason+"\n"+Autopilot.Goal(last,target);
        return (data.Favorites.Contains(game.Path)?"★  ":"")+game.Title+"\n"+game.Store+
            $"    {sessions.Length} partidas    {(int)duration.TotalHours}h {duration.Minutes}min"+
            (last?.Average>0?$"    Última média {last.Average:F0} FPS":"")+
            "\nPerfil sugerido    "+recommended+(last==null?"":"\n"+SessionAnalysis.Advice(last));
    }
    static bool IsGameExe(string path,GameEntry game)=>Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
        path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&game.Matches(Path.GetFullPath(path))&&File.Exists(path);
}
