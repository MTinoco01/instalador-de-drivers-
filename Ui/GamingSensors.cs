using Core;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Ui;

sealed class Frames : IDisposable
{
    readonly string name="MTinocoBoost"+Guid.NewGuid().ToString("N");
    readonly Process process=new();
    public readonly FrameStats Stats=new();
    int index=-1,chain=-1;
    readonly long started=Environment.TickCount64;
    bool attempted;
    public void TryStandardCapture(GameApp game){
        if(attempted||bridge!=null||Environment.TickCount64-started<5000||Interlocked.Read(ref last)!=0)return;
        attempted=true;Authorize(game,false);
    }
    string? primary;
    long last;
    FrameBridge? bridge;
    public bool Requesting=>bridge?.Running==true;
    public string CaptureStatus=>bridge?.Status??Status;
    public void Authorize(GameApp game,bool elevate=true)
    {
        if(Requesting || Summary(true)!="")return;
        var capture=new FrameBridge(ms=>{
            Stats.Push(ms);
            Interlocked.Exchange(ref last,Environment.TickCount64);
        });
        bridge=capture;
        _=Task.Run(()=>capture.Run(game,elevate));
    }
    static string? Tool()=>new[]{
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Intel\PresentMon\PresentMon.exe")
    }.FirstOrDefault(File.Exists);
    public string Status="Aguardando quadros";
    public Frames(int pid)
    {
        var tool=Tool();
        if(tool==null){Status="PresentMon não encontrado";return;}
        try{
            process.StartInfo=new(tool,$"--process_id {pid} --output_stdout --v1_metrics --no_console_stats --no_track_input --session_name {name} --terminate_on_proc_exit"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            process.OutputDataReceived+=(_,e)=>{if(e.Data!=null)Parse(e.Data);};
            process.ErrorDataReceived+=(_,e)=>{if(e.Data?.Length>0)Status="PresentMon · "+e.Data[..Math.Min(90,e.Data.Length)];};
            process.EnableRaisingEvents=true;
            process.Exited+=(_,_)=>Status="PresentMon encerrou. Use Autorizar FPS para tentar a captura DirectX.";
            process.Start();process.BeginOutputReadLine();process.BeginErrorReadLine();
        }catch(Exception ex){Status=ex.Message;}
    }
    void Parse(string line)
    {
        if(Requesting)return;
        var fields=line.Split(',');
        if(index<0 || line.Contains("FrameTime",StringComparison.OrdinalIgnoreCase) || line.Contains("MsBetweenPresents",StringComparison.OrdinalIgnoreCase)){
            index=FrameStats.FrameColumn(fields);
            chain=Array.FindIndex(fields,x=>x.Trim(' ','"').Equals("SwapChainAddress",StringComparison.OrdinalIgnoreCase));return;
        }
        if(index<0 || fields.Length<=Math.Max(index,chain) ||
            !double.TryParse(fields[index].Trim('"'),NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)||!double.IsFinite(ms)||ms<=0||ms>60000)return;
        if(chain>=0){
            if(primary!=fields[chain] && Environment.TickCount64-Interlocked.Read(ref last)<1500 && primary!=null)return;
            primary=fields[chain];
        }
        Stats.Push(ms);Interlocked.Exchange(ref last,Environment.TickCount64);
    }
    public string Summary(bool compact=false)
    {
        var ms=Stats.CurrentMs();
        var low=compact?null:Stats.Read().Low;
        if(ms==null || Environment.TickCount64-Interlocked.Read(ref last)>3500)return compact?"":CaptureStatus;
        return $"{1000/ms:F0} FPS"+(compact?"":$"    {ms:F1} ms"+(low.HasValue?$"    1% low {low:F0}":""));
    }
    public void Dispose()
    {
        bridge?.Dispose();
        try{
            if(!process.HasExited){
                using var end=Process.Start(new ProcessStartInfo(process.StartInfo.FileName,$"--session_name {name} --terminate_existing_session"){
                    UseShellExecute=false,CreateNoWindow=true});
                if(!process.WaitForExit(1200))process.Kill();
            }
        }catch(Exception){}
        process.Dispose();
    }
}

sealed class Sensors
{
    public record Report(double? CpuTemp,double? GpuTemp,double? CpuMHz,double? GpuMHz,double? Power,double? Vram,double? Capacity,double? Ram,double? Usage,string Net,bool? Thermal,uint? GpuLoad,bool Direct,bool? PowerCap=null);
    static double? Number(string? raw)=>double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:null;
    public static string F(double? n)=>n?.ToString("F0")??"—";
    static long retrySensor;
    static double? CpuTemp()
    {
        if(Environment.TickCount64<Interlocked.Read(ref retrySensor))return null;
        foreach(var scope in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
            try{
                using var query=new ManagementObjectSearcher(scope,"SELECT * FROM Sensor WHERE SensorType='Temperature'");
                using var sensors=query.Get();
                var max=sensors.Cast<ManagementObject>().Where(s=>s["Identifier"]?.ToString()?.Contains("cpu",StringComparison.OrdinalIgnoreCase)==true)
                    .Select(s=>s["Value"]==null?(double?)null:Convert.ToDouble(s["Value"])).Where(n=>n>0&&n<130).Max();
                if(max!=null)return max;
            }catch(Exception){}
        }
        Interlocked.Exchange(ref retrySensor,Environment.TickCount64+60000);return null;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx([In,Out] ulong[] data);
    public static (double? GiB,double? Usage) Memory()
    {
        var m=new ulong[8];m[0]=64;
        if(!GlobalMemoryStatusEx(m)||m[1]==0)return (null,null);
        return ((m[1]-m[2])/1073741824d,100d*(m[1]-m[2])/m[1]);
    }
    long lastRx,lastTx,lastTime;
    string Traffic()
    {
        long rx=0,tx=0;
        foreach(var a in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
            n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count>0)){
            var data=a.GetIPStatistics();rx+=data.BytesReceived;tx+=data.BytesSent;
        }
        long now=Environment.TickCount64;
        double seconds=Math.Max(.01,(now-lastTime)/1000d);
        string message=lastTime==0?"Medindo tráfego…":$"↓ {Math.Max(0,rx-lastRx)*8/1e6/seconds:F2} Mbps    ↑ {Math.Max(0,tx-lastTx)*8/1e6/seconds:F2} Mbps";
        lastRx=rx;lastTx=tx;lastTime=now;
        return message;
    }
    [DllImport("powrprof.dll")]
    static extern uint CallNtPowerInformation(int level,IntPtr input,int inputSize,[Out]uint[] output,int size);
    public uint[] CoreClocks {get;private set;}=[];
    public double? Fan {get;private set;}
    public Report Read(bool light=false)
    {
        double? mhz=null;
        double?[] gpu=new double?[7];
        var (ram,usage)=Memory();
        var processors=new uint[6*Environment.ProcessorCount];
        if(!light&&CallNtPowerInformation(11,IntPtr.Zero,0,processors,processors.Length*4)==0)
            {CoreClocks=processors.Where((_,i)=>i%6==2).ToArray();mhz=CoreClocks.Max();}
        bool direct=Nvidia.Read(gpu,out var thermal,out var load);
        if(!direct&&!light)try{
            var tool=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
            if(File.Exists(tool)){
                using var p=Process.Start(new ProcessStartInfo(tool,"--query-gpu=temperature.gpu,clocks.gr,memory.used,memory.total,power.draw --format=csv,noheader,nounits"){
                    UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true})!;
                if(!p.WaitForExit(2200))p.Kill();
                else if(p.ExitCode==0 && p.StandardOutput.ReadLine()?.Split(',') is {Length:5} values)
                    gpu=values.Select(Number).ToArray();
            }
        }catch(Exception){}
        string network="Tráfego indisponível";
        try{network=Traffic();}catch(NetworkInformationException){}
        Fan=gpu.ElementAtOrDefault(5);
        return new(CpuTemp(),gpu[0],mhz,gpu[1],gpu[4],gpu[2],gpu[3],ram,usage,network,thermal,load,direct,gpu.ElementAtOrDefault(6) is double powerCap?powerCap>0:null);
    }
    public static string Advice(Report r,string cpu,string gpu)
    {
        var warnings=new List<string>();
        if(r.PowerCap==true)warnings.Add("A GPU atingiu o limite de potência configurado.");
        if(r.Thermal==true)warnings.Add("A GPU reduziu a frequência por temperatura.");
        if(r.CpuTemp>=90 || r.GpuTemp>=85)warnings.Add("Temperatura elevada. Confira ventilação e limite de FPS.");
        if(r.Usage>=85)warnings.Add("RAM acima de 85%. Revise navegadores, Docker e WSL.");
        if(r.Vram>=r.Capacity*.92 && r.Capacity>0)warnings.Add("VRAM quase cheia. Reduza texturas.");
        if(Number(gpu.TrimEnd('%'))>=95)warnings.Add("GPU muito ocupada. Teste resolução menor.");
        if(Number(cpu.TrimEnd('%'))>=90)warnings.Add("CPU muito ocupada. Revise os aplicativos em segundo plano.");
        return warnings.Count==0?"Nenhum limite atingido nas leituras disponíveis.":string.Join(" ",warnings);
    }
}
