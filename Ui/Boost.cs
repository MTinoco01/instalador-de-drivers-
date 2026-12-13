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
    public record Sample(string Cpu,string Gpu,string Ram);
    public Sample Read()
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
        return new(cpu,gpu,ram);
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

    bool ownsBoost;
    void BuildBoost()
    {
        var page=Page("Game Boost","Game Booster","Priorize o jogo e escolha quais aplicativos podem usar menos CPU.");
        var accent=new SolidColorBrush(Color.FromRgb(255,134,148));
        var muted=new SolidColorBrush(Color.FromRgb(190,186,199));
        var hero=Add(page,new Border{CornerRadius=new CornerRadius(16),Padding=new Thickness(22,18,22,18),
            Background=new LinearGradientBrush(Color.FromRgb(72,18,34),Color.FromRgb(26,22,32),0)});
        var idleBackground=hero.Background;
        var activeBackground=new LinearGradientBrush(Color.FromRgb(12,64,49),Color.FromRgb(19,29,32),0);
        var green=new SolidColorBrush(Color.FromRgb(101,230,164));
        hero.BorderThickness=new Thickness(1);
        var head=new DockPanel();hero.Child=head;
        var emblem=new Border{Width=72,Height=72,Background=new SolidColorBrush(Color.FromRgb(113,28,48)),
            CornerRadius=new CornerRadius(36),Margin=new Thickness(0,0,20,0),BorderBrush=accent,BorderThickness=new Thickness(1),
            Child=new TextBlock{Text="\uE7FC",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=36,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var idleIcon=emblem.Background;
        var activeIcon=new SolidColorBrush(Color.FromRgb(15,94,66));
        head.Children.Add(emblem);
        var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(actions,Dock.Right);head.Children.Add(actions);
        var heading=new StackPanel{VerticalAlignment=VerticalAlignment.Center};head.Children.Add(heading);
        var caption=new TextBlock{Text="SESSÃO DE JOGO",Foreground=accent,FontWeight=FontWeights.Bold,FontSize=12};
        heading.Children.Add(caption);
        var state=Add(heading,new TextBlock{FontSize=21,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        var hint=new TextBlock{Foreground=Brushes.LightGray,TextWrapping=TextWrapping.Wrap};
        heading.Children.Add(hint);
        var meters=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3};
        page.Children.Add(meters);
        StackPanel Card(Panel parent)
        {
            var content=new StackPanel();
            Add(parent,new Border{Style=(Style)FindResource("Tile"),Child=content});
            return content;
        }
        TextBlock Metric(string title,string glyph,string hint)
        {
            var card=Card(meters);
            card.ToolTip=hint;
            var row=new DockPanel();
            card.Children.Add(row);
            row.Children.Add(new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=glyph,
                FontSize=22,Foreground=accent,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center});
            row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,Foreground=muted,FontWeight=FontWeights.SemiBold});
            var value=new TextBlock{FontSize=23,FontWeight=FontWeights.SemiBold,Text="—",HorizontalAlignment=HorizontalAlignment.Right};
            row.Children.Add(value);
            return value;
        }
        var cpu=Metric("CPU","\uE950","Uso total do processador");
        var gpu=Metric("GPU","\uE7F4","Uso do motor gráfico mais ocupado");
        var ram=Metric("RAM","\uE964","Memória física em uso");
        var live=new TextBlock{FontSize=12,Foreground=muted,TextWrapping=TextWrapping.Wrap};
        page.Children.Add(live);
        var columns=new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        page.Children.Add(columns);
        var settings=Card(columns);
        Add(settings,new TextBlock{Text="Perfil de desempenho",FontSize=18,FontWeight=FontWeights.SemiBold});
        var profile=Add(settings,new ComboBox{ItemsSource=new[]{"Leve · apenas segundo plano","Equilibrado · priorizar jogo","Desempenho · agressivo + alto consumo"},SelectedIndex=2});
        var auto=Add(settings,new CheckBox{Content="Restaurar ao fechar o jogo",IsChecked=true});
        LabelLine(settings,"Jogo aberto");
        var target=Add(settings,new ComboBox());
        var background=Card(columns);
        Grid.SetColumn(columns.Children[1],1);
        var count=Add(background,new TextBlock{FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        var tools=Bar(background);
        var toggle=Add(tools,new Button{Content="Marcar todos",Padding=new Thickness(12,8,12,8)});

        var list=new StackPanel();
        var scroll=new ScrollViewer{MaxHeight=200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        scroll.Content=list;background.Children.Add(scroll);
        LabelLine(background,"Os marcados cedem prioridade de CPU ao jogo. Eles continuam abertos e podem responder mais devagar.");
        LabelLine(settings,"Desempenho ativa o plano Alto desempenho e aumenta o consumo de energia. Ao sair, os ajustes são restaurados.");
        var selected=new HashSet<GameApp>();
        BoostCandidate[] all=[];
        GameApp? Target()=>profile.SelectedIndex==0?null:(target.SelectedItem as BoostCandidate)?.App;
        void Count()
        {
            int total=all.Count(x=>x.App!=Target());
            count.Text=$"Segundo plano  ·  {selected.Count} de {total}";
            toggle.IsEnabled=total>0;
            toggle.Content=total>0 && selected.Count==total?"Desmarcar todos":"Marcar todos";
            hint.Text=profile.SelectedIndex==0
                ?selected.Count==0?"Marque ao menos um aplicativo.":"Pronto para ativar."
                :Target() is GameApp game?$"Jogo selecionado · {game.Name}":profile.SelectedIndex==2?"Pode ativar agora. Vou aguardar um jogo reconhecido.":"Abra e selecione um jogo.";
        }
        void Render()
        {
            list.Children.Clear();
            if(Target() is GameApp game)selected.Remove(game);
            Count();
            if(!all.Any(c=>c.App!=Target()))LabelLine(list,"Nenhuma outra janela com prioridade normal disponível.");
            foreach(var c in all.Where(c=>c.App!=Target()).OrderByDescending(c=>c.Ram))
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

            target.IsEnabled=auto.IsEnabled=profile.SelectedIndex!=0;
            Render();
        };
        target.SelectionChanged+=(_,_)=>Render();
        toggle.Click+=(_,_)=>{
            var available=all.Where(x=>x.App!=Target()).Select(x=>x.App).ToArray();
            if(selected.Count==available.Length)selected.Clear();
            else selected.UnionWith(available);
            Render();
        };
        Local(tools,"Atualizar lista",()=>{Load(BoostCandidates());return $"{all.Length} janelas disponíveis.";});
        Render();
        var meter=new BoostMeter();
        string session="";
        bool loadedMetrics=false;
        GameApp? watching=null;
        bool active=false,first=true,reading=false,waitingGame=false,detecting=false;
        var existing=new HashSet<GameApp>();
        DateTime nextDetection=DateTime.MinValue;
        int generation=0;
        void Status()
        {
            bool pending=GameBoost.Pending;
            Count();
            hint.Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            columns.Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            hero.Background=active?activeBackground:idleBackground;
            emblem.Background=active?activeIcon:idleIcon;
            hero.BorderBrush=emblem.BorderBrush=caption.Foreground=active?green:accent;
            state.Foreground=active?Brushes.Aquamarine:Brushes.White;
            state.Text=pending?(active?session:"Restauração pendente"):"Desativado";
            actions.Children[0].Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            actions.Children[1].Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        }
        string Restore()
        {
            watching=null;
            GameBoost.End();
            ownsBoost=active=waitingGame=false;generation++;first=true;loadedMetrics=false;
            Status();
            return "Sessão encerrada. Configurações restauradas quando ainda estavam sob controle do Game Boost.";
        }
        Local(actions,"Ativar Game Booster",()=>{
            var game=Target();
            if(profile.SelectedIndex==1 && game==null)return "Escolha o jogo aberto.";
            if(profile.SelectedIndex==0 && selected.Count==0)return "Marque pelo menos um aplicativo em segundo plano.";
            bool power=profile.SelectedIndex==2;
            string summary=(game==null?"":$"Priorizar {game}\n")+
                string.Join("\n",selected.Select(a=>"Reduzir prioridade de "+a))+
                (power?"\nUsar Alto desempenho, se disponível.":"");
            if(game==null && power)summary+="\nPriorizar o próximo jogo reconhecido.";
            if(!Ask(summary+"\n\nAplicar nesta sessão?"))return "Cancelado.";
            try
            {
                GameBoost.Begin(game,selected,power);
                generation++;
                watching=auto.IsChecked==true?game:null;
                ownsBoost=active=true;
                waitingGame=game==null && power;
                existing=all.Select(x=>x.App).ToHashSet();
                session=$"Ativo  ·  {game?.Name??(waitingGame?"Aguardando jogo":"Leve")}  ·  {selected.Count} em segundo plano"+(power?"  ·  Alto desempenho":"");
                return session;
            }
            finally{Status();}
        });
        ((Button)actions.Children[0]).Style=(Style)FindResource("Primary");
        Local(actions,"Restaurar sessão",Restore);
        Status();
        DateTime nextRead=DateTime.MinValue,nextList=DateTime.MinValue;
        timer.Tick+=async (_,_)=>{
            if(active && !GameBoost.Pending)
            {
                ownsBoost=active=waitingGame=false;watching=null;generation++;first=true;Status();
            }
            if(waitingGame && !detecting && DateTime.UtcNow>=nextDetection)
            {
                detecting=true;
                int request=generation;
                try
                {
                    var games=await Task.Run(BoostCandidates);
                    if(request!=generation || !waitingGame || stop.IsCancellationRequested)return;
                    var found=games.FirstOrDefault(x=>x.Game && !existing.Contains(x.App));
                    if(found!=null)
                    {
                        waitingGame=false;
                        GameBoost.AttachGame(found.App);
                        watching=auto.IsChecked==true?found.App:null;
                        session=$"Ativo · {found.App.Name} · Alto desempenho";
                        Status();
                    }
                }
                catch(Exception ex)
                {
                    waitingGame=false;
                    session="Alto desempenho · jogo sem prioridade extra";
                    Status();output.Text=ex.Message+" Restaure a sessão e selecione o jogo manualmente.";
                }
                finally{detecting=false;nextDetection=DateTime.UtcNow.AddSeconds(3);}
            }
            if(watching!=null)
            {
                try{if(!GameBoost.Running(watching))output.Text=Restore();}
                catch(Exception ex){watching=null;output.Text="Restaure manualmente. "+ex.Message;}
            }
            if(!page.IsVisible){loadedMetrics=false;return;}
            if(reading || DateTime.UtcNow<nextRead)return;
            reading=true;
            int version=generation;
            try
            {
                if(!busy && !GameBoost.Pending && !target.IsDropDownOpen && (first || DateTime.UtcNow>=nextList))
                {
                    var items=await Task.Run(BoostCandidates);
                    if(!busy && !GameBoost.Pending && !target.IsDropDownOpen && version==generation &&
                        (first || !items.Select(x=>x.App).SequenceEqual(all.Select(x=>x.App))))Load(items);
                    first=false;nextList=DateTime.UtcNow.AddSeconds(10);
                }
                if(!loadedMetrics)live.Text="Lendo contadores do Windows…";
                var sample=await Task.Run(meter.Read);
                if(version!=generation || !page.IsVisible)return;
                loadedMetrics=true;
                cpu.Text=sample.Cpu;gpu.Text=sample.Gpu;ram.Text=sample.Ram;
                live.Text="";
            }
            catch(Exception ex){live.Text="Leitura indisponível · "+ex.Message;}
            finally{reading=false;nextRead=DateTime.UtcNow.AddSeconds(2);}
        };
    }
}
