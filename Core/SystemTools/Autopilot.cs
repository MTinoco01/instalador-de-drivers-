namespace Core;

public record ExitReport(string Exe,int? Code,DateTimeOffset End,string Findings="",bool Failure=false,bool Checked=false);
public record Recommendation(int Mode,string Reason);
public static class Autopilot
{
    public static bool Matches(GameLog log,GameEntry game)=>log.GamePath==null?
        string.Equals(log.Title,game.Title,StringComparison.OrdinalIgnoreCase):
        string.Equals(log.GamePath,game.Path,StringComparison.OrdinalIgnoreCase);
    public static Recommendation Choose(IEnumerable<GameLog> history,GameEntry game,string[] modes,int target,bool battery=false,bool hot=false,bool low=false)
    {
        if(battery)return new(3,"Na bateria, o perfil prioriza autonomia.");
        if(hot)return new(1,"Temperatura elevada na leitura inicial.");
        if(low)return new(5,"Pouca memória disponível. Revise os aplicativos abertos.");
        var recent=history.Where(h=>Matches(h,game)).TakeLast(24).ToArray();
        if(recent.LastOrDefault() is {} last){
            if(last.Exit?.Failure==true)return new(1,"A última sessão registrou uma falha. Confira o histórico.");
            if(last.Thermal==true||last.GpuPeak>=85||last.CpuPeak>=90)return new(1,"Temperatura elevada na última sessão.");
        }
        // Require repeated measurements of at least two profiles. Cap benefit above target.
        var rankings=recent.Where(h=>h.Seconds>=60&&h.Average>0&&h.Low>0&&h.Exit?.Failure!=true)
            .GroupBy(h=>Array.IndexOf(modes,h.Mode)).Where(g=>g.Key is 1 or 2 or 3 or 4 or 5 or 8 && g.Count()>=2)
            .Select(g=>new{Mode=g.Key,N=g.Count(),Score=g.Average(h=>
                .65*Math.Min(target,h.Low!.Value)+.35*Math.Min(target,h.Average!.Value)-
                Math.Max(0,(h.GpuPeak??0)-78)-Math.Max(0,(h.CpuPeak??0)-82)-(h.Thermal==true?target:0)-
                LoadPenalty(h))})
            .OrderByDescending(x=>x.Score).ThenBy(x=>x.Mode).ToArray();
        if(rankings.Length<2)return new(5,"Para comparar, registre duas partidas de pelo menos 1 min com FPS e 1% low em cada um de dois perfis.");
        var top=rankings[0];
        return new(top.Mode,$"{top.N} sessões neste perfil. A comparação prioriza 1% low, média até {target} FPS, temperatura, memória e consumo medido.");
    }
    static double LoadPenalty(GameLog h)
    {
        var samples=h.Analysis?.Timeline;
        if(samples==null||samples.Length<3)return 0;
        double pressure=samples.Count(p=>p.Ram>=90||p.Vram>=92)/(double)samples.Length;
        return pressure*4+Math.Min(3,Math.Max(0,(h.Analysis?.WattsPeak??0)-75)/25);
    }
    public static string Goal(GameLog? h,int fps){
        if(h?.Average is not >0)return $"Meta de {fps} FPS. Grave uma partida com captura de quadros.";
        if(h.Low>=fps)return $"Meta de {fps} FPS atingida inclusive no 1% low.";
        if(h.Average>=fps)return h.Low==null?"Média atingida. Faltam quadros para avaliar estabilidade.":"Média atingida com quedas. Confira os quadros lentos e teste um limite estável.";
        var step=h.Analysis?.Timeline.Any(p=>p.Vram>=92)==true?"Reduza texturas primeiro.":
            h.GpuUsage>=90?"Teste reduzir a escala de renderização em 10% ou use reconstrução em Qualidade.":
            h.CpuUsage>=85?"Reduza distância de visão e densidade de objetos.":"Teste um nível abaixo nas sombras e repita o mesmo trecho.";
        return $"Última média {h.Average:F0} de {fps} FPS. {step}";
    }
}
