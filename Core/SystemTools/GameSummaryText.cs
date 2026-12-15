namespace Core;

public static class GameSummaryText
{
    public static string Report(GameLog log)
    {
        var fps=log.Average is >0?$"{log.Average:F0} FPS médios":"FPS indisponível";
        var stability=log.Low is >0 && log.Average is >0
            ?$"1% low {log.Low:F0} FPS | Estabilidade {Math.Min(100,100*log.Low.Value/log.Average.Value):F0}%"
            :"Estabilidade sem dados suficientes";
        var incident=log.Exit?.Failure==true?"O Windows registrou uma falha nesta partida. ":"";
        return $"{log.Title} | {log.Mode}\n{fps} | {stability}\n"+incident+SessionAnalysis.Advice(log).Split('\n')[0];
    }
}
