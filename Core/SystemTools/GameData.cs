using Microsoft.Win32;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Core;

public record GameEntry(string Title,string Store,string Path,bool FileOnly=false,string? Artwork=null)
{
    public string? LauncherId {get;init;}
    public string? LaunchUri=>Store switch{
        "Steam" when uint.TryParse(LauncherId,out var id)&&id>0=>$"steam://rungameid/{id}",
        "Epic" when LauncherId!=null&&Regex.IsMatch(LauncherId,@"\A[a-zA-Z0-9_-]{1,160}\z")=>
            $"com.epicgames.launcher://apps/{LauncherId}?action=launch&silent=true",
        _=>null};
    public bool Matches(string path)=>FileOnly?Path.Equals(path,StringComparison.OrdinalIgnoreCase):
        path.StartsWith(Path.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    public override string ToString()=>$"{Title}  ·  {Store}";
}
public record GameRule(int Mode,bool Auto,bool Quiet,bool Power,bool Priority,bool Overlay);
public record GameLog(DateTimeOffset Start,string Title,string Mode,int Seconds,string[] Apps,double? Average,double? Low,
    double? CpuPeak,double? GpuPeak,double? RamPeak,double? VramPeak,string Network,double? CpuUsage=null,double? GpuUsage=null,int? SlowFrames=null,bool? Thermal=null,SessionAnalysis? Analysis=null,ExitReport? Exit=null,string? GamePath=null,string? DisplayDriver=null)
{
    public override string ToString()=>$"{Title} · {Mode} · {Start.LocalDateTime:g} · {TimeSpan.FromSeconds(Seconds):g}";
}
public record HudOptions(int Mode=1,int Corner=0,int Size=1,int Color=0,int Opacity=90,bool Chart=true,bool Alerts=true);
public record PanelSize(double Width,double Height);
public record PanelSpot(double X,double Y,bool Open,bool Pin,double Width=0,double Height=0)
{
    public Dictionary<string,PanelSize>? Views {get;init;}
}
public record ThemePreset(int Theme,int Accent,string Hex,int Glow,int Scale);
[Flags]
public enum HudMetric { Fps=1, Low=2, Cpu=4, Gpu=8, Ram=16, Vram=32, Temperature=64, Ping=128, All=255 }
public class GameData
{
    public string CustomColor {get;set;}="#38BDF8";
    public int Glow {get;set;}=70;
    public int UiScale {get;set;}=100;
    public Dictionary<string,ThemePreset> Themes {get;set;}=new();
    public DateTimeOffset? LastScan {get;set;}
    public bool LastPartial {get;set;}
    public int OverlaySurface {get;set;}=1;
    public bool HideChrome {get;set;}=true;
    public bool CustomMetrics {get;set;}
    public HudMetric Metrics {get;set;}=HudMetric.All;
    public Dictionary<string,Dictionary<string,PanelSpot>> Panels {get;set;}=new();
    public bool CompactPins {get;set;}
    public bool LightMonitoring {get;set;}
    public bool SnapPanels {get;set;}=true;
    public bool AutoFade {get;set;}=true;
    public bool CompactStats {get;set;}
    public bool FpsAlerts {get;set;}=true;
    public bool Autopilot {get;set;}
    public int Accent {get;set;}
    public Dictionary<string,int> Targets {get;set;}=new();
    public int Theme {get;set;}
    public bool Weekly {get;set;}
    public DateTime Reviewed {get;set;}
    public List<string> HiddenGames {get;set;}=[];
    public List<string> ProtectedApps {get;set;}=["Discord","Spotify"];
    public Dictionary<string,long> ArchivedSeconds {get;set;}=new();
    public Dictionary<string,HudMetric> GameMetrics {get;set;}=new();
    public bool UseStore {get;set;}=true;
    public bool AutoMinimal {get;set;}
    public bool Protected(string name)=>ProtectedApps.Contains(name,StringComparer.OrdinalIgnoreCase);
    public TimeSpan Played(GameEntry g)=>TimeSpan.FromSeconds(ArchivedSeconds.GetValueOrDefault(g.Path)+
        History.Where(h=>Core.Autopilot.Matches(h,g)).Sum(h=>(long)h.Seconds));
    public List<string> Favorites {get;set;}=[];
    public Dictionary<string,string> Covers {get;set;}=new();
    public Dictionary<string,string> Launchers {get;set;}=new();
    public List<string> Connections {get;set;}=[];
    public HudOptions Hud {get;set;}=new();
    public List<GameEntry> Added {get;set;}=[];
    public Dictionary<string,GameRule> Rules {get;set;}=new();
    public List<GameLog> History {get;set;}=[];
    static string Location=>Path.Combine(Storage.UserRoot,"games.json");
    public static GameData Load()
    {
        if(!File.Exists(Location))return new();
        var data=JsonSerializer.Deserialize<GameData>(File.ReadAllBytes(Location))??throw new InvalidDataException();
        data.HiddenGames??=[];data.ProtectedApps??=[];data.ArchivedSeconds??=new();data.GameMetrics??=new();
        data.Panels??=new();data.Themes??=new();
        data.Metrics&=HudMetric.All;
        if(data.Metrics==0)data.Metrics=HudMetric.All;
        data.OverlaySurface=Math.Clamp(data.OverlaySurface,0,2);
        data.Hud??=new();
        if(data.Targets==null||data.Favorites==null||data.Connections==null||data.Covers==null||data.Launchers==null||data.Added==null||data.Rules==null||data.History==null||data.Rules.Values.Any(r=>r==null||r.Mode is <0 or >8)||
            data.History.Any(h=>h?.Apps==null)||data.Added.Any(g=>string.IsNullOrWhiteSpace(g?.Path)||!g.FileOnly))throw new InvalidDataException();
        return data;
    }
    public void Save()
    {
        foreach(var old in History.SkipLast(150))
            if(old.GamePath is string path)ArchivedSeconds[path]=ArchivedSeconds.GetValueOrDefault(path)+old.Seconds;
        History=History.TakeLast(150).ToList();
        Manifests.Atomic(Location,JsonSerializer.SerializeToUtf8Bytes(this));
    }
    static string Field(string text,string key)=>Regex.Match(text,"\""+key+"\"\\s*\"([^\"]+)\"").Groups[1].Value;
    public static GameEntry[] Discover()
    {
        var games=new List<GameEntry>();
        static void Try(Action action)
        {
            try{action();}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException){}
        }
        void Add(string name,string store,string path,string? artwork=null,string? launcherId=null)
        {
            if(string.IsNullOrWhiteSpace(name)||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!Directory.Exists(path))return;
            path=Path.GetFullPath(path);
            if(path!=Path.GetPathRoot(path))games.Add(new GameEntry(name,store,path,false,artwork){LauncherId=launcherId});
        }
        Try(()=>{
            var steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){steam};
            Try(()=>{
                var vdf=File.ReadAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"));
                foreach(Match m in Regex.Matches(vdf,"\"path\"\\s*\"([^\"]+)\""))roots.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            });
            foreach(var root in roots)Try(()=>{
                if(root.StartsWith(@"\\"))return;
                foreach(var file in Directory.EnumerateFiles(Path.Combine(root,"steamapps"),"appmanifest_*.acf"))Try(()=>{
                    var body=File.ReadAllText(file);
                    string dir=Field(body,"installdir");
                    if(dir.Length==0 || dir.Contains("..") || dir.IndexOfAny(['\\','/',':'])>=0 || Field(body,"appid")=="228980")return;
                    string? art=null;
                    if(uint.TryParse(Field(body,"appid"),out var id)&&!steam.StartsWith(@"\\")){
                        var cache=Path.Combine(steam,"appcache","librarycache");
                        art=new[]{Path.Combine(cache,id.ToString(),"library_600x900.jpg"),Path.Combine(cache,id+"_library_600x900.jpg"),
                            Path.Combine(cache,id.ToString(),"library_600x900.png"),Path.Combine(cache,id.ToString(),"header.jpg")}.FirstOrDefault(File.Exists);
                        if(art==null)Try(()=>{
                            var folder=Path.Combine(cache,id.ToString());
                            art=Directory.EnumerateFiles(folder,"*",new EnumerationOptions{
                                RecurseSubdirectories=true,MaxRecursionDepth=1,AttributesToSkip=FileAttributes.ReparsePoint})
                                .Take(80).FirstOrDefault(path=>Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" &&
                                    Path.GetFileName(path).Contains("600x900",StringComparison.OrdinalIgnoreCase));
                        });
                    }
                    Add(Field(body,"name"),"Steam",Path.Combine(root,"steamapps","common",dir),art,Field(body,"appid"));
                });
            });
        });
        Try(()=>{
            var manifests=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),@"Epic\EpicGamesLauncher\Data\Manifests");
            foreach(var file in Directory.EnumerateFiles(manifests,"*.item"))Try(()=>{
                using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
                var r=doc.RootElement;
                Add(r.GetProperty("DisplayName").GetString()??"","Epic",r.GetProperty("InstallLocation").GetString()??"",null,
                    r.TryGetProperty("AppName",out var app)?app.GetString():null);
            });
        });
        Try(()=>{
            using var registry=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry32);
            using var gog=registry.OpenSubKey(@"SOFTWARE\GOG.com\Games");
            if(gog==null)return;
            foreach(var id in gog.GetSubKeyNames().Where(n=>ulong.TryParse(n,out _)))Try(()=>{
                using var item=gog.OpenSubKey(id);
                if(item?.GetValue("path") is string folder&&item.GetValue("gameName") is string name)
                    Add(name,"GOG Games",folder,launcherId:id);
            });
        });
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))
            foreach(var store in new[]{"XboxGames","GOG Games","Riot Games"})Try(()=>{
                foreach(var dir in Directory.EnumerateDirectories(Path.Combine(drive.Name,store)))
                    if(!Path.GetFileName(dir).StartsWith('.') && !dir.EndsWith("Riot Client"))
                        Add(Path.GetFileName(dir),store,dir);
            });
        return games.DistinctBy(g=>g.Path,StringComparer.OrdinalIgnoreCase).OrderBy(g=>g.Title).ToArray();
    }
}

public sealed class FrameStats
{
    readonly Queue<double> recent=new();
    readonly Dictionary<int,long> histogram=new();
    double total,fastest=double.MaxValue,slowest;
    public FrameRange Range(){
        lock(recent){
            if(frames==0)return new(null,null,null);
            long count=(frames+999)/1000,left=count;
            double sum=0;
            foreach(var (key,n) in histogram.OrderByDescending(x=>x.Key)){
                long take=Math.Min(left,n);sum+=take*key/10d;
                left-=take;if(left==0)break;
            }
            return new(1000/slowest,1000/fastest,frames>=1000?1000*count/sum:null);
        }
    }
    long frames;
    public int SlowFrames {get;private set;}
    public double[] Recent(){lock(recent)return recent.ToArray();}
    public static int FrameColumn(string[] header)
    {
        foreach(string key in new[]{"MsBetweenPresents","FrameTime","CPUFrameTime"}){
            int index=Array.FindIndex(header,s=>s.Trim(' ','"').Equals(key,StringComparison.OrdinalIgnoreCase));
            if(index>=0)return index;
        }
        return -1;
    }
    public static FrameStats FromCsv(IEnumerable<string> rows)
    {
        var stats=new FrameStats();
        using var it=rows.GetEnumerator();
        if(!it.MoveNext())throw new InvalidDataException("Arquivo vazio.");
        var header=it.Current.Split(',').Select(s=>s.Trim(' ','"')).ToArray();
        int index=FrameColumn(header);
        if(index<0)throw new InvalidDataException("Não foi encontrada uma coluna de tempo de quadro do PresentMon.");
        int pid=Array.IndexOf(header,"ProcessID");
        int chain=Array.IndexOf(header,"SwapChainAddress");
        string? stream=null;
        while(it.MoveNext()){
            var cells=it.Current.Split(',');
            if(cells.Length!=header.Length || !double.TryParse(cells[index].Trim('"'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double value) || value<=0)continue;
            string id=(pid>=0?cells[pid]:"")+"|"+(chain>=0?cells[chain]:"");
            stream??=id;
            if(stream==id)stats.Push(value);
        }
        if(stats.frames==0)throw new InvalidDataException("Nenhum quadro válido.");
        return stats;
    }
    public void Push(double ms)
    {
        if(!double.IsFinite(ms)||ms<=0||ms>60000)return;
        lock(recent){
            int key=(int)Math.Max(1,Math.Round(ms*10));
            histogram[key]=histogram.GetValueOrDefault(key)+1;
            if(ms>50)SlowFrames++;
            fastest=Math.Min(ms,fastest);slowest=Math.Max(ms,slowest);
            frames++;total+=ms;recent.Enqueue(ms);
            if(recent.Count>120)recent.Dequeue();
        }
    }
    public double? CurrentMs(){lock(recent)return recent.Count==0?null:recent.Average();}
    public (double? Mean,double? Low,double? Last) Read()
    {
        lock(recent){
            if(frames==0)return (null,null,null);
            long count=(frames+99)/100,left=count;
            double sum=0;
            foreach(var (key,n) in histogram.OrderByDescending(x=>x.Key)){
                long take=Math.Min(left,n);sum+=take*key/10d;
                left-=take;if(left==0)break;
            }
            return (1000*frames/total,frames>=100?1000*count/sum:null,recent.Average());
        }
    }
}
public sealed class Latency
{
    readonly Queue<long?> times=new();
    public void Add(long? value){times.Enqueue(value);if(times.Count>60)times.Dequeue();}
    public string Report()
    {
        if(times.Count==0)return "Sem amostras";
        var ok=times.Where(t=>t.HasValue).Select(t=>t!.Value).ToArray();
        string jitter=ok.Length<2?"—":ok.Zip(ok.Skip(1),(a,b)=>Math.Abs(a-b)).Average().ToString("F1");
        return ok.Length==0?$"Sem resposta ICMP · {times.Count} tentativas":
            $"Ping {ok.Average():F0} ms  ·  jitter {jitter} ms  ·  perda {1-(double)ok.Length/times.Count:P0}  ·  {times.Count} amostras";
    }
}
