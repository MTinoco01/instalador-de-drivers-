using Core;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace Ui;
public partial class MainWindow
{
    static ProcessStartInfo? StoreLaunch(GameEntry game){
        if(game.FileOnly)return null;
        if(game.LaunchUri is string uri){
            using var handler=Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(uri.Split(':')[0]);
            if(handler?.GetValue("URL Protocol")!=null)return new(uri){UseShellExecute=true};
        }
        if(game.Store=="GOG Games"&&ulong.TryParse(game.LauncherId,out var id)){
            var client=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"GOG Galaxy","GalaxyClient.exe");
            if(File.Exists(client))return new(client){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(client)!,
                ArgumentList={"/command=runGame","/gameId="+id,"/path="+game.Path}};
        }
        return null;
    }
    static string? ReadDisplayDrivers(){
        try{
            using var query=new System.Management.ManagementObjectSearcher("SELECT Name,DriverVersion FROM Win32_VideoController");
            using var result=query.Get();
            var versions=new List<string>();
            foreach(System.Management.ManagementObject item in result){
                using(item)if(item["DriverVersion"] is string version)versions.Add(item["Name"]+" "+version);
            }
            return versions.Count==0?null:string.Join(" | ",versions.Order());
        }catch(Exception){return null;}
    }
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
        var duration=data.Played(game);
        int target=data.Targets.GetValueOrDefault(game.Path,60);
        var choice=Autopilot.Choose(sessions,game,profileNames,target);
        var recommended=profileNames[choice.Mode]+"    "+choice.Reason+"\n"+Autopilot.Goal(last,target);
        return (data.Favorites.Contains(game.Path)?"★  ":"")+game.Title+"\n"+game.Store+
            $"    {sessions.Length} partidas    {(int)duration.TotalHours}h {duration.Minutes}min"+
            (last?.Average>0?$"    Última média {last.Average:F0} FPS":"")+
            "\nPerfil sugerido    "+recommended+(last==null?"":"\n"+string.Join("\n",new[]{GameInsights.Compare(sessions,last),GameInsights.Diagnosis(last),SessionAnalysis.Advice(last)}.Where(x=>x.Length>0)));
    }
    static bool IsGameExe(string path,GameEntry game)=>Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
        path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&game.Matches(Path.GetFullPath(path))&&File.Exists(path);
}
