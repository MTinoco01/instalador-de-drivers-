using Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ui;

sealed class BoostMeter
{
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx([In,Out] ulong[] data);
    ulong lastTotal,lastIdle;
    Dictionary<string,CounterSample> previous=new();
    bool unavailable;
    double? Gpu()
    {
        if(unavailable)return null;
        try
        {
            var counters=new PerformanceCounterCategory("GPU Engine").ReadCategory();
            var samples=counters.Values.Cast<InstanceDataCollection>().First(c=>c.Values.Cast<InstanceData>().Any(x=>x.Sample.CounterType==PerformanceCounterType.Timer100Ns));
            var current=new Dictionary<string,CounterSample>();
            var engines=new Dictionary<string,double>();
            foreach(InstanceData d in samples.Values)
            {
                int index=d.InstanceName.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                if(index<0)continue;
                current[d.InstanceName]=d.Sample;
                if(!previous.TryGetValue(d.InstanceName,out var old))continue;
                string engine=d.InstanceName[index..];
                engines[engine]=engines.GetValueOrDefault(engine)+CounterSample.Calculate(old,d.Sample);
            }
            previous=current;
            return engines.Count==0?null:Math.Clamp(engines.Values.Max(),0,100);
        }
        catch {unavailable=true;return null;}
    }
    public string Read()
    {
        string cpu="—",ram="—";
        if(GetSystemTimes(out var idle,out var kernel,out var user))
        {
            ulong total=kernel+user;
            if(lastTotal>0 && total>lastTotal)
                cpu=$"{Math.Clamp(100-100d*(idle-lastIdle)/(total-lastTotal),0,100):F0}%";
            lastTotal=total;lastIdle=idle;
        }
        var mem=new ulong[8];
        mem[0]=64;
        if(GlobalMemoryStatusEx(mem))ram=$"{(mem[1]-mem[2])/1073741824d:F1} GiB";
        string gpu=Gpu() is double value?$"{value:F0}%":"—";
        return $"CPU   {cpu}       GPU   {gpu}       RAM   {ram}";
    }
}

public partial class MainWindow
{
    record BoostCandidate(GameApp App,long? Ram,bool Game)
    {
        public override string ToString()=>$"{(Game?"Jogo provável · ":"")}{App}"+(Ram.HasValue?$" · {Ram} MiB":"");
    }
    static BoostCandidate[] BoostCandidates()=>GameBoost.Apps().Select(app=>{
        long? ram=null;
        bool game=false;
        try
        {
            using var p=Process.GetProcessById(app.Pid);
            if(p.StartTime.ToUniversalTime().Ticks==app.Started)
            {
                ram=p.WorkingSet64/1048576;
                string path=p.MainModule?.FileName??"";
                game=new[]{@"\steamapps\common\",@"\Epic Games\",@"\XboxGames\",@"\MTA San Andreas",@"\FiveM.app\",@"\Riot Games\"}
                    .Any(x=>path.Contains(x,StringComparison.OrdinalIgnoreCase))
                    || new[]{"gta_sa","GTA5","tlou-ii","cs2","Minecraft.Windows","Multi Theft Auto","RDR2"}.Contains(app.Name,StringComparer.OrdinalIgnoreCase);
            }
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){}
        return new BoostCandidate(app,ram,game);
    }).ToArray();

    void BuildBoost()
    {
        var page=Page("Game Boost","Game Boost","Ajuste a prioridade da CPU durante a partida. Nenhum aplicativo será fechado.");
        StackPanel Card()
        {
            var content=new StackPanel();
            Add(page,new Border{Style=(Style)FindResource("Tile"),Child=content});
            return content;
        }
        var monitor=Card();
        var state=Add(monitor,new TextBlock{FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        var live=Add(monitor,new TextBlock{FontSize=17,TextWrapping=TextWrapping.Wrap});
        var comparison=Add(monitor,new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray});
        LabelLine(monitor,"Uso do PC • GPU indica o motor mais ocupado. Traço indica leitura indisponível. As amostras não medem FPS.");
        var actions=Bar(monitor);
        var settings=Card();
        LabelLine(settings,"Perfil da sessão");
        var profile=Add(settings,new ComboBox{ItemsSource=new[]{"Leve · reduzir apenas os aplicativos marcados","Equilibrado · priorizar jogo e reduzir os marcados","Agressivo · equilibrado com alto desempenho"},SelectedIndex=1});
        var energy=Add(settings,new CheckBox{Content="Usar plano Alto desempenho (maior consumo de energia)"});
        var auto=Add(settings,new CheckBox{Content="Restaurar ao fechar o jogo",IsChecked=true});
        LabelLine(settings,"Jogo aberto • detecção por nome e pasta de instalação");
        var target=Add(settings,new ComboBox());
        var tools=Bar(settings);
        var order=Add(tools,new CheckBox{Content="Ordenar por RAM",IsChecked=true,VerticalAlignment=VerticalAlignment.Center});
        var background=Card();
        var count=Add(background,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var list=new StackPanel();
        var scroll=new ScrollViewer{MaxHeight=200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        scroll.Content=list;background.Children.Add(scroll);
        LabelLine(background,"São listadas janelas com prioridade normal. A memória é medida ao atualizar a lista. Fechar o atualizador também restaura a sessão.");
        var selected=new HashSet<GameApp>();
        BoostCandidate[] all=[];
        GameApp? Target()=>profile.SelectedIndex==0?null:(target.SelectedItem as BoostCandidate)?.App;
        void Count()=>count.Text=$"Reduzir prioridade em segundo plano  ·  {selected.Count} marcado(s)";
        void Render()
        {
            list.Children.Clear();
            if(Target() is GameApp game)selected.Remove(game);
            Count();
            foreach(var c in all.Where(c=>c.App!=Target()).OrderByDescending(c=>order.IsChecked==true?c.Ram:null))
            {
                var check=Add(list,new CheckBox{Content=c.ToString(),IsChecked=selected.Contains(c.App)});
                check.Click+=(_,_)=>{if(check.IsChecked==true)selected.Add(c.App);else selected.Remove(c.App);Count();};
            }
        }
        void Load(BoostCandidate[] items)
        {
            var prior=(target.SelectedItem as BoostCandidate)?.App;
            all=items;
            selected.IntersectWith(all.Select(x=>x.App));
            target.ItemsSource=all.OrderByDescending(x=>x.Game).ToArray();
            target.SelectedItem=all.FirstOrDefault(x=>x.App==prior)??all.FirstOrDefault(x=>x.Game&&!selected.Contains(x.App));
            Render();
        }
        profile.SelectionChanged+=(_,_)=>{
            energy.IsChecked=profile.SelectedIndex==2;
            target.IsEnabled=auto.IsEnabled=profile.SelectedIndex!=0;
            Render();
        };
        target.SelectionChanged+=(_,_)=>Render();
        order.Click+=(_,_)=>Render();
        Local(tools,"Atualizar lista",()=>{Load(BoostCandidates());return $"{all.Length} janelas disponíveis.";});
        Local(tools,"Desmarcar todos",()=>{selected.Clear();Render();return "Seleção limpa.";});
        var meter=new BoostMeter();
        string latest="",before="",session="";
        GameApp? watching=null;
        bool active=false,first=true,reading=false;
        int generation=0;
        void Status()
        {
            bool pending=GameBoost.Pending;
            settings.IsEnabled=background.IsEnabled=!pending;
            state.Text=pending?(active?session:"Restauração pendente"):"Desativado";
            actions.Children[0].Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            actions.Children[1].Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        }
        string Restore()
        {
            watching=null;
            GameBoost.End();
            active=false;generation++;first=true;latest="";
            Status();
            return "Sessão encerrada. Configurações restauradas quando ainda estavam sob controle do Game Boost.";
        }
        Local(actions,"Ativar Game Boost",()=>{
            var game=Target();
            if(profile.SelectedIndex!=0 && game==null)return "Escolha o jogo aberto.";
            if(game==null && selected.Count==0)return "Marque pelo menos um aplicativo em segundo plano.";
            bool power=energy.IsChecked==true;
            string summary=(game==null?"":$"Priorizar {game}\n")+
                string.Join("\n",selected.Select(a=>"Reduzir prioridade de "+a))+
                (power?"\nUsar Alto desempenho, se disponível.":"");
            if(!Ask(summary+"\n\nAplicar nesta sessão?"))return "Cancelado.";
            try
            {
                GameBoost.Begin(game,selected,power);
                generation++;
                watching=auto.IsChecked==true?game:null;
                active=true;
                session=$"Ativo  ·  {game?.Name??"Leve"}  ·  {selected.Count} em segundo plano"+(power?"  ·  Alto desempenho":"");
                before=latest==""?"Sem leitura":latest;
                comparison.Text="Antes   "+before+"\nAguardando nova amostra…";
                return session;
            }
            finally{Status();}
        });
        ((Button)actions.Children[0]).Style=(Style)FindResource("Primary");
        Local(actions,"Restaurar sessão",Restore);
        Status();
        DateTime nextRead=DateTime.MinValue,nextList=DateTime.MinValue;
        timer.Tick+=async (_,_)=>{
            if(watching!=null)
            {
                try{if(!GameBoost.Running(watching))output.Text=Restore();}
                catch(Exception ex){watching=null;output.Text="Restaure manualmente. "+ex.Message;}
            }
            if(!page.IsVisible){latest="";return;}
            if(reading || DateTime.UtcNow<nextRead)return;
            reading=true;
            int version=generation;
            try
            {
                if(!GameBoost.Pending && !target.IsDropDownOpen && (first || DateTime.UtcNow>=nextList))
                {
                    var items=await Task.Run(BoostCandidates);
                    if(!GameBoost.Pending && !target.IsDropDownOpen && version==generation &&
                        (first || !items.Select(x=>x.App).SequenceEqual(all.Select(x=>x.App))))Load(items);
                    first=false;nextList=DateTime.UtcNow.AddSeconds(10);
                }
                if(latest=="")live.Text="Lendo contadores do Windows…";
                var sample=await Task.Run(meter.Read);
                if(version!=generation || !page.IsVisible)return;
                latest=sample;
                live.Text="Agora   "+sample;
                if(active)comparison.Text="Antes   "+before+"\nApós ativar   "+sample;
            }
            catch(Exception ex){live.Text="Leitura indisponível · "+ex.Message;}
            finally{reading=false;nextRead=DateTime.UtcNow.AddSeconds(2);}
        };
    }
}
