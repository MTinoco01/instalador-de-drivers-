namespace Core;

public static class GameInsights
{
    public static string Pressure(Moment point)=>point switch{
        {CpuTemperature:>=90} or {GpuTemperature:>=85}=>"temperatura alta",
        {Vram:>=92}=>"VRAM",
        {Ram:>=90}=>"RAM",
        {Disk:>=90}=>"disco",
        {Gpu:>=95}=>"GPU",
        {Cpu:>=90}=>"CPU",
        _=>""
    };

    public static string Diagnosis(GameLog game){
        var incidents=game.Analysis?.Incidents??[];
        var group=incidents.GroupBy(Pressure).Where(g=>g.Key.Length>0)
            .OrderByDescending(g=>g.Sum(p=>p.Slow)).FirstOrDefault();
        return group==null?"":$"Possível gargalo | {group.Key} em {group.Count()} de {incidents.Length} intervalos com travadas registrados.";
    }

    public static bool Comparable(GameLog log)=>log.Seconds>=60&&log.Average>0&&log.Low>0&&log.Exit?.Failure!=true;
    public static string Compare(IEnumerable<GameLog> history,GameLog last){
        if(last.GamePath==null||!Comparable(last))return "";
        var valid=history.Where(h=>h.Start<=last.Start&&Comparable(h)&&
            string.Equals(h.GamePath,last.GamePath,StringComparison.OrdinalIgnoreCase)).OrderByDescending(h=>h.Start).ToArray();
        var notes=new List<string>();
        var same=valid.Where(h=>h.DisplayDriver==last.DisplayDriver).ToArray();
        var baseline=same.Where(h=>h.Mode=="Só medir").Take(5).ToArray();
        var mode=last.Mode=="Só medir"?same.FirstOrDefault(h=>h.Mode!="Só medir")?.Mode:last.Mode;
        var boosted=same.Where(h=>h.Mode==mode).Take(5).ToArray();
        static double Change(GameLog[] a,GameLog[] b,Func<GameLog,double> metric)=>100*(a.Average(metric)/b.Average(metric)-1);
        if(baseline.Length>0&&boosted.Length>0){
            var fps=Change(boosted,baseline,x=>x.Average!.Value);
            var low=Change(boosted,baseline,x=>x.Low!.Value);
            notes.Add($"{mode} ({boosted.Length}) vs. Só medir ({baseline.Length}) | FPS {fps:+0.0;-0.0;0}% | 1% low {low:+0.0;-0.0;0}%");
        }
        if(last.DisplayDriver!=null){
            var runs=valid.Where(h=>h.Mode==last.Mode&&h.DisplayDriver!=null).ToArray();
            var current=runs.TakeWhile(x=>x.DisplayDriver==last.DisplayDriver).ToArray();
            var before=runs.Skip(current.Length).ToArray();
            var previous=before.TakeWhile(x=>x.DisplayDriver==before[0].DisplayDriver).Take(5).ToArray();
            if(previous.Length>=2&&current.Length>=2){
                var delta=Change(current.Take(5).ToArray(),previous,x=>x.Average!.Value);
                if(delta<=-10)notes.Add($"Média de FPS {delta:F0}% após a troca do driver gráfico. Compare a mesma cena e configurações antes de atribuir a queda ao driver.");
            }
        }
        return string.Join("\n",notes);
    }
}
