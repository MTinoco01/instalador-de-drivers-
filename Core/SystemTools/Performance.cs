using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Core;

public record MemoryInfo(double Available,double Used,double Limit)
{
    public bool Low=>Available<1.5 || Limit-Used<2 || Used>=0.9*Limit;
    public override string ToString()=>$"RAM disponível {Available:F1} GiB    Comprometida {Used:F1} de {Limit:F1} GiB";
    [DllImport("psapi.dll")]static extern bool GetPerformanceInfo([Out]byte[] buffer,int size);
    public static MemoryInfo? Read()
    {
        // PERFORMANCE_INFORMATION starts with DWORD cb, aligned SIZE_T fields.
        byte[] data=new byte[104];
        if(IntPtr.Size!=8 || !GetPerformanceInfo(data,data.Length))return null;
        double scale=BitConverter.ToUInt64(data,80)/1073741824d;
        if(scale==0)return null;
        double GiB(int offset)=>BitConverter.ToUInt64(data,offset)*scale;
        return new(GiB(40),GiB(8),GiB(16));
    }
}
public sealed class AdaptivePolicy
{
    int high,low;
    public bool Busy {get;private set;}
    public bool Update(bool pressure,bool recovered)
    {
        high=pressure?high+1:0;
        low=!pressure&&recovered?low+1:0;
        bool before=Busy;
        if(high>=3)Busy=true;
        else if(low>=6)Busy=false;
        return Busy!=before;
    }
}
public static class Benchmark
{
    public static string Compare(GameLog baseline,GameLog test)
    {
        if(!string.Equals(baseline.Title,test.Title,StringComparison.OrdinalIgnoreCase)||(baseline.GamePath!=null&&test.GamePath!=null&&!string.Equals(baseline.GamePath,test.GamePath,StringComparison.OrdinalIgnoreCase)))return "Escolha duas sessões do mesmo jogo.";
        var rows=new List<string>();
        void Row(string label,double? a,double? b,string unit)
        {
            if(a.HasValue&&b.HasValue)rows.Add($"{label}    {a:F1} → {b:F1} {unit}    ({b-a:+0.0;-0.0;0})");
        }
        Row("FPS médio",baseline.Average,test.Average,"FPS");
        Row("1% low",baseline.Low,test.Low,"FPS");
        Row("CPU média",baseline.CpuUsage,test.CpuUsage,"%");
        Row("GPU média",baseline.GpuUsage,test.GpuUsage,"%");
        Row("Pico CPU",baseline.CpuPeak,test.CpuPeak,"°C");
        Row("Pico GPU",baseline.GpuPeak,test.GpuPeak,"°C");
        Row("Pico RAM",baseline.RamPeak,test.RamPeak,"GiB");
        Row("Pico VRAM",baseline.VramPeak,test.VramPeak,"MiB");
        if(baseline.SlowFrames.HasValue&&test.SlowFrames.HasValue&&baseline.Seconds>0&&test.Seconds>0)
            Row("Quadros acima de 50 ms",baseline.SlowFrames*60d/baseline.Seconds,test.SlowFrames*60d/test.Seconds,"por min");
        if(baseline.Average==null||test.Average==null)rows.Add("Sem FPS nas duas sessões para calcular a diferença.");
        if(Math.Min(baseline.Seconds,test.Seconds)<60 || Math.Max(baseline.Seconds,test.Seconds)>Math.Min(baseline.Seconds,test.Seconds)*1.5)
            rows.Add("Durações pouco comparáveis. Repita o mesmo trecho com as mesmas configurações.");
        if(test.Thermal==true)rows.Add($"{test.Title} teve limitação térmica na segunda sessão. Teste um limite de FPS menor.");
        else if(test.GpuUsage>=95)rows.Add($"Em {test.Title}, teste uma escala de resolução menor e compare o mesmo trecho.");
        else if(test.CpuUsage>=90)rows.Add($"Em {test.Title}, teste reduzir distância de visão e densidade de objetos.");
        return string.Join(Environment.NewLine,rows);
    }
}
