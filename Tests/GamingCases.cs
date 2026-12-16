using Core;
using System.Text.Json;
using static ScannerCases;

static class GamingCases
{
    public static void Run()
    {
        var oldUi=JsonSerializer.Deserialize<GameData>("{}")!;
        Check(oldUi.Metrics==HudMetric.All&&!oldUi.CustomMetrics&&oldUi.UiScale==100&&oldUi.Themes.Count==0,
            "configuração anterior abre com métricas e tamanho padrão");
        oldUi.CustomMetrics=true;
        oldUi.Metrics=HudMetric.Gpu|HudMetric.Ping;
        oldUi.Themes["Teste"]=new(2,5,"#26AFDD",35,110);
        oldUi.OverlaySurface=2;
        var restoredUi=JsonSerializer.Deserialize<GameData>(JsonSerializer.Serialize(oldUi))!;
        Check(restoredUi.Themes["Teste"]==oldUi.Themes["Teste"]&&restoredUi.Metrics==oldUi.Metrics&&
            restoredUi.CustomMetrics&&restoredUi.OverlaySurface==2,"tema, métricas e fundo transparente");
        var legacy=JsonSerializer.Deserialize<PanelSpot>("""{"X":0.1,"Y":0.2,"Open":true,"Pin":true}""");
        Check(legacy is {Width:0,Height:0,Pin:true,Open:true},"layout anterior sem tamanho");
        var spot=new PanelSpot(-.05,1.1,true,true,426,232);
        var views=spot with{Views=new(){["summary"]=new(330,151),["line"]=new(480,88)}};
        var roundTrip=JsonSerializer.Deserialize<PanelSpot>(JsonSerializer.Serialize(views))!;
        Check(roundTrip.Width==426 && roundTrip.Views?["summary"].Height==151 && roundTrip.Views["line"].Width==480,
            "dimensões independentes por visualização do overlay");
        var layout=new GameData{CompactPins=true,Panels=new(){["test"]=new(){["Rede"]=spot}}};
        var saved=JsonSerializer.Deserialize<GameData>(JsonSerializer.Serialize(layout))!;
        Check(saved.CompactPins && saved.Panels["test"]["Rede"]==spot,"tamanho e posição externa do overlay");
        Check(FrameStats.FrameColumn(["ProcessID"," \"CPUFrameTime\" "])==1 &&
            FrameStats.FrameColumn(["FrameTime","MsBetweenPresents"])==1,"formatos do PresentMon");
        var healthy=HealthScore.Evaluate(42,28,null,50,0,0,null);
        Check(healthy.Value==100&&healthy.Advice.Length==0,"sem penalizar sensor ausente");
        Check(HealthScore.Evaluate(null,null,null,null,null,null,null).Value==null,"sem nota inventada");
        Check(HealthScore.Evaluate(98,2,95,93,6,1,2).Value==0,"limites da saúde");
        var game=new GameEntry("Jogo","Steam",@"D:\Games\Demo");
        Check(game.Matches(@"d:\games\demo\bin\test.exe")&&!game.Matches(@"D:\Games\Demo2\test.exe"),"pasta exata");
        var manual=new GameEntry("Manual","Manual",@"D:\Games\test.exe",true);
        Check(!manual.Matches(@"C:\Other\test.exe"),"executável exato");
        var csv=new[]{"ProcessID,SwapChainAddress,MsBetweenPresents"}
            .Concat(Enumerable.Repeat("1,A,10",99)).Concat(["1,A,20","2,A,50","1,B,100","1,A,NaN"]);
        var (mean,low,last)=FrameStats.FromCsv(csv).Read();
        Check(Math.Abs(mean!.Value-100000d/1010)<0.001 && low==50 && last==10.1,"FPS, 1% low e frametime");
        var stats=new FrameStats();stats.Push(double.NaN);stats.Push(-1);
        Check(stats.Read().Mean==null,"quadros inválidos");
        stats.Push(50);stats.Push(51);
        Check(stats.SlowFrames==1 && stats.Recent().Length==2,"quadros lentos");
        Check(new MemoryInfo(5,19,20).Low && new MemoryInfo(1,10,20).Low && !new MemoryInfo(4,10,20).Low,"margem de memória");
        var policy=new AdaptivePolicy();
        Check(!policy.Update(true,false)&&!policy.Update(true,false)&&policy.Update(true,false)&&policy.Busy,"pressão sustentada");
        for(int i=0;i<5;i++)Check(!policy.Update(false,true),"aguardar recuperação");
        Check(policy.Update(false,true)&&!policy.Busy,"recuperação sustentada");
        var log=new GameLog(DateTimeOffset.Now,"Demo","Teste",90,[],null,null,null,70,6,null,"");
        var difference=Benchmark.Compare(log,log with{Seconds=300,GpuPeak=75});
        Check(difference.Contains("Sem FPS")&&difference.Contains("Pico GPU")&&difference.Contains("Durações"),"comparação parcial");
        Check(Benchmark.Compare(log,log with{Title="Outro"}).Contains("mesmo jogo"),"evitar comparação entre jogos");
        var hist=new FrameStats();
        for(int i=0;i<999;i++)hist.Push(10);
        Check(hist.Range().LowPointOne==null,"amostra insuficiente para 0,1%");
        hist.Push(100);
        Check(hist.Range()==new FrameRange(10,100,10),"faixa e 0,1% low");
        var cooling=new CoolingPolicy();
        Check(!cooling.Update(null,86,false)&&!cooling.Update(null,86,false)&&cooling.Update(null,86,false),"calor sustentado");
        for(int i=0;i<14;i++)Check(!cooling.Update(null,72,false),"resfriamento");
        Check(cooling.Update(null,72,false)&&!cooling.Cooling,"retorno térmico");
        var incident=new Moment(10,55,95,93,98,95,4,35,null);
        var sample=log with{Analysis=new(hist.Range(),[incident],[incident],35,0)};
        Check(SessionAnalysis.Advice(sample).Contains("VRAM")&&SessionAnalysis.Advice(sample).Contains("Disco"),"indícios durante quedas");
        string[] profiles=["Leve","Equilibrado","Desempenho","Econômico","Extremo","Inteligente","Personalizado","Só medir","Competitivo"];
        GameLog fast=log with{Title=game.Title,Mode=profiles[1],Average=92,Low=81};
        GameLog unstable=fast with{Mode=profiles[2],Average=110,Low=25};
        Check((game with{LauncherId="480"}).LaunchUri=="steam://rungameid/480" &&
            (game with{Store="Epic",LauncherId="demo?flag"}).LaunchUri==null,"identificadores de launcher");
        Check(oldUi.Protected("SPOTIFY")&&oldUi.Protected("discord"),"proteção de aplicativos");
        var beforeDriver=fast with{GamePath=game.Path,DisplayDriver="1",Start=fast.Start.AddDays(-1)};
        var afterDriver=fast with{GamePath=game.Path,DisplayDriver="2",Average=64};
        Check(GameInsights.Compare([beforeDriver,beforeDriver,afterDriver,afterDriver],afterDriver).Contains("troca"),"alerta de queda após driver");
        Check(GameInsights.Compare([beforeDriver,afterDriver],afterDriver)=="","dados insuficientes para driver");
        var measure=afterDriver with{Mode="Só medir",Average=52};
        Check(GameInsights.Compare([measure,afterDriver],afterDriver).Contains("1% low"),"benchmark automático");
        var spike=new Moment(20,40,80,50,96,null,4,null,null,63,74);
        Check(GameInsights.Pressure(spike)=="VRAM"&&spike.Context().Contains("74"),"contexto das travadas");
        Check(new GameData{ArchivedSeconds={[game.Path]=120},History=[afterDriver]}.Played(game).TotalSeconds==210,"tempo acumulado");
        var runs=new[]{fast,fast,unstable,unstable};
        Check(Autopilot.Choose(runs,game,profiles,90).Mode==1,"priorizar estabilidade");
        Check(Autopilot.Choose(runs.Take(3),game,profiles,90).Mode==5,"não inventar perfil com dados insuficientes");
        Check(Autopilot.Choose(runs,game,profiles,90,true).Mode==3,"autonomia");
        Check(!Autopilot.Matches(fast with{GamePath="Outra pasta"},game),"distinguir títulos iguais");
        Check(Autopilot.Goal(fast,60).Contains("atingida"),"meta cumprida");
        var latency=new Latency();
        latency.Add(10);latency.Add(14);latency.Add(null);latency.Add(10);
        Check(latency.Report().Contains("25")&&latency.Report().Contains("11 ms"),"perda e ping médio");
        Console.WriteLine("Game Booster OK · jogos, captura CSV, média, 1% low, tempo de quadro e rede");
    }
}
