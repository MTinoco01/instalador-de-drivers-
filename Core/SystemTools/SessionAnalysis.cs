namespace Core;

public record FrameRange(double? Minimum,double? Maximum,double? LowPointOne)
{
    public override string ToString()=>Minimum.HasValue?$"FPS instantâneo    mín. {Minimum:F1}    máx. {Maximum:F1}"+(LowPointOne.HasValue?$"    0,1% low {LowPointOne:F1}":""):"";
}
public record Moment(int Second,int? Cpu,int? Gpu,int? Ram,int? Vram,int? Disk,int Slow,double? Watts,string? Background,double? CpuTemperature=null,double? GpuTemperature=null)
{
    public string Context(){
        var values=new List<string>();
        void Add(string name,int? value){if(value.HasValue)values.Add($"{name} {value}%");}
        Add("CPU",Cpu);Add("GPU",Gpu);Add("RAM",Ram);Add("VRAM",Vram);Add("Disco",Disk);
        if(CpuTemperature.HasValue)values.Add($"CPU {CpuTemperature:F0} °C");
        if(GpuTemperature.HasValue)values.Add($"GPU {GpuTemperature:F0} °C");
        if(Background!=null)values.Add(Background);
        return $"{TimeSpan.FromSeconds(Second):g}    {Slow} quadros lentos    "+string.Join("    ",values);
    }
}
public record SessionAnalysis(FrameRange Range,Moment[] Timeline,Moment[] Incidents,double? WattsPeak,int CoolingEvents,int PowerLimits=0)
{
    public static string Advice(GameLog game){
        var points=game.Analysis?.Incidents??[];
        var tips=new List<string>();
        if(game.Thermal==true||game.GpuPeak>=85||game.CpuPeak>=90)tips.Add("Temperatura elevada. Teste um limite de FPS menor e confira a ventilação.");
        if(points.Any(p=>p.Vram>=92))tips.Add("VRAM perto do limite durante quedas. Reduza a qualidade das texturas.");
        if(points.Any(p=>p.Ram>=90))tips.Add("RAM sob pressão. Revise o consumo por aplicativo em Saúde.");
        if(points.Any(p=>p.Disk>=90))tips.Add("Disco ocupado durante quedas. Confira downloads e cópias em andamento.");
        if(game.GpuUsage>=95||points.Count(p=>p.Gpu>=95)>=2)tips.Add("GPU muito ocupada. Teste reduzir a escala de resolução ou as sombras.");
        if(game.CpuUsage>=90||points.Count(p=>p.Cpu>=90)>=2)tips.Add("CPU muito ocupada. Teste reduzir distância de visão e aplicativos em segundo plano.");
        if(game.Average>0&&game.Low<game.Average*.6)tips.Add("Grande diferença entre a média e o 1% low. Compare o mesmo trecho com um limite de FPS estável.");
        if(game.Average==null)tips.Add("Sem captura de quadros. Use Autorizar FPS durante a partida.");
        return tips.Count==0?"Sem gargalo claro nas amostras disponíveis.":string.Join("\n",tips);
    }
}
public sealed class CoolingPolicy
{
    int hot,cool;
    bool requireCpu,requireGpu;
    public bool Cooling {get;private set;}
    public bool Update(double? cpu,double? gpu,bool throttled){
        hot=cpu>=90||gpu>=85||throttled?hot+1:0;
        requireCpu|=cpu>=90;
        requireGpu|=gpu>=85||throttled;
        cool=(!requireCpu||cpu.HasValue)&&(!requireGpu||gpu.HasValue)&&!throttled&&(cpu!=null||gpu!=null)&&(cpu==null||cpu<82)&&(gpu==null||gpu<77)?cool+1:0;
        bool before=Cooling;
        if(hot>=3)Cooling=true;
        if(cool>=15)Cooling=false;
        if(!Cooling&&hot==0)requireCpu=requireGpu=false;
        return before!=Cooling;
    }
}
