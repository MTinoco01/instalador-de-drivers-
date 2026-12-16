using Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Ui;
sealed class SessionRecorder:IDisposable
{
    readonly Queue<Moment> history=new();
    readonly List<Moment> incidents=[];
    readonly Stopwatch elapsed=Stopwatch.StartNew();
    readonly CoolingPolicy policy=new();
    PerformanceCounter? disk;
    int slow,coolingEvents,powerLimits;
    double? peak;
    bool adaptive;
    long nextProbe;
    Dictionary<(int,long),double> previous=[];
    double previousTime;
    string? lastApp;
    public string? Background(int game)
    {
        if(!diskStarted){
            diskStarted=true;
            PerformanceCounter? probe=null;
            try{
                probe=new("PhysicalDisk","% Idle Time","_Total",true);probe.NextValue();
                lock(diskLock){if(!disposed){disk=probe;probe=null;}}
            }catch(Exception){}finally{probe?.Dispose();}
        }
        if(Environment.TickCount64<nextProbe)return lastApp;
        nextProbe=Environment.TickCount64+6000;
        var snapshot=new Dictionary<(int,long),double>();
        var totals=new Dictionary<string,(double Seconds,long Bytes)>();
        using var self=Process.GetCurrentProcess();
        int session=self.SessionId;
        foreach(var app in Process.GetProcesses()){
            using(app)try{
                if(app.Id==game||app.Id==Environment.ProcessId||app.SessionId!=session)continue;
                var key=(app.Id,app.StartTime.Ticks);
                double cpu=app.TotalProcessorTime.TotalSeconds;
                snapshot[key]=cpu;
                string name=app.ProcessName;
                var past=totals.GetValueOrDefault(name);
                totals[name]=(past.Seconds+Math.Max(0,cpu-previous.GetValueOrDefault(key,cpu)),past.Bytes+app.WorkingSet64);
            }catch(Exception ex)when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
        }
        double time=elapsed.Elapsed.TotalSeconds;
        double span=Math.Max(.1,time-previousTime)*Environment.ProcessorCount;
        previousTime=time;previous=snapshot;
        var load=totals.OrderByDescending(k=>k.Value.Seconds).FirstOrDefault();
        var ram=totals.OrderByDescending(k=>k.Value.Bytes).FirstOrDefault();
        lastApp=load.Value.Seconds/span>=.05?$"{load.Key} CPU {load.Value.Seconds/span:P0}":
            ram.Value.Bytes>=1073741824?$"{ram.Key} RAM {ram.Value.Bytes/1073741824d:F1} GiB":null;
        return lastApp;
    }
    public SessionRecorder(bool manage){
        adaptive=manage;
        // Counter initialization can be slow. Only sample when this session is active.
    }
    bool diskStarted,disposed;
    readonly object diskLock=new();
    public void Dispose(){lock(diskLock){disposed=true;disk?.Dispose();disk=null;}}
    public string? Sample(BoostMeter.Sample basic,Sensors.Report detail,FrameStats frames,string? background)
    {
        static int? Percent(string s)=>int.TryParse(s.TrimEnd('%'),out var n)?n:null;
        int? diskUse=null;
        try{if(disk!=null)diskUse=(int)Math.Clamp(100-disk.NextValue(),0,100);}catch{Dispose();}
        int current=frames.SlowFrames,delta=current-slow;slow=current;
        if(detail.PowerCap==true)powerLimits++;
        if(detail.Power is double w)peak=Math.Max(w,peak??0);
        var point=new Moment((int)elapsed.Elapsed.TotalSeconds,Percent(basic.Cpu),Percent(basic.Gpu),
            (int?)detail.Usage,detail.Capacity>0?(int?)(100*detail.Vram/detail.Capacity):null,diskUse,delta,detail.Power,delta>0?background:null,detail.CpuTemp,detail.GpuTemp);
        history.Enqueue(point);if(history.Count>180)history.Dequeue();
        if(delta>0){
            incidents.Add(point);
            if(incidents.Count>12)incidents.Remove(incidents.MinBy(x=>x.Slow)!);
        }
        if(adaptive&&policy.Update(detail.CpuTemp,detail.GpuTemp,detail.Thermal==true)){
            try{
                GameBoost.Cooling(policy.Cooling);
                if(policy.Cooling)coolingEvents++;
                return policy.Cooling?"Temperatura alta. Plano Equilibrado ativado.":"Temperatura estabilizada. Alto desempenho restaurado.";
            }catch(Exception ex){adaptive=false;return "Controle térmico pausado · "+ex.Message;}
        }
        return null;
    }
    public SessionAnalysis Finish(FrameStats stats){
        Dispose();
        return new(stats.Range(),history.ToArray(),incidents.ToArray(),peak,coolingEvents,powerLimits);
    }
}
public partial class MainWindow
{
    static void Review(Panel panel,GameLog game)
    {
        if(game.Exit is {} exit){
            LabelLine(panel,exit.Failure?"Possível falha ao encerrar":exit.Code==0?"Saída normal":"Encerramento do jogo");
            if(exit.Findings.Length>0)LabelLine(panel,exit.Findings);
            if((exit.Failure||exit.Code!=0||exit.Findings.Length>0)&&game.Analysis?.Timeline is {Length:>0} timeline){
                var samples=timeline.Where(x=>x.Second>=game.Seconds-60).ToArray();
                if(samples.Length>0){
                    var tail=new StackPanel();
                    Add(panel,new Expander{Header="Últimos 60 segundos registrados",Content=tail});
                    LabelLine(tail,string.Join("\n",samples.Select(x=>x.Context())));
                }
            }
        }
        LabelLine(panel,"Assistente de desempenho");
        LabelLine(panel,SessionAnalysis.Advice(game));
        if(game.Analysis is not {} a)return;
        if(a.Range.Minimum.HasValue)LabelLine(panel,a.Range.ToString());
        if(a.WattsPeak.HasValue)LabelLine(panel,$"Pico da GPU    {a.WattsPeak:F1} W");
        if(a.PowerLimits>0)LabelLine(panel,$"Limite de potência da GPU atingido em {a.PowerLimits} leituras.");
        if(a.CoolingEvents>0)LabelLine(panel,$"Ajustes para o plano Equilibrado    {a.CoolingEvents}");
        if(a.Timeline.Length>1){
            LabelLine(panel,"Uso de 0 a 100% nas últimas "+a.Timeline.Length+" amostras");
            void Plot(string name,Brush brush,Func<Moment,int?> read){
                if(!a.Timeline.Any(x=>read(x)!=null))return;
                var row=new DockPanel();
                row.Children.Add(new TextBlock{Text=name,Foreground=brush,Width=55,VerticalAlignment=VerticalAlignment.Center});
                var canvas=new Canvas{Width=540,Height=44,Background=Brushes.Black};
                var line=new System.Windows.Shapes.Polyline{Stroke=brush,StrokeThickness=2};
                for(int i=0;i<a.Timeline.Length;i++)
                    if(read(a.Timeline[i]) is int value)line.Points.Add(new Point(i*538d/(a.Timeline.Length-1),42-value*.4));
                canvas.Children.Add(line);
                row.Children.Add(new Viewbox{Child=canvas,MaxHeight=48,Stretch=Stretch.Uniform});
                Add(panel,row);
            }
            Plot("CPU",Brushes.SkyBlue,x=>x.Cpu);Plot("GPU",Brushes.LightGreen,x=>x.Gpu);Plot("RAM",Brushes.SandyBrown,x=>x.Ram);
        }
        if(a.Incidents.Length>0)LabelLine(panel,"Intervalos com mais quadros acima de 50 ms. As leituras são simultâneas e não comprovam a causa.\n"+
            string.Join("\n",a.Incidents.OrderByDescending(x=>x.Slow).Take(6).Select(x=>x.Context())));
    }
}
