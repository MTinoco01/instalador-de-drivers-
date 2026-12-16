using Core;
using System.IO;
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
    public Sample Read(uint? nvidia=null)
    {
        string cpu="",ram="";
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
        string gpu=nvidia.HasValue?$"{nvidia}%":Gpu() is double value?$"{value:F0}%":"";
        return new(cpu,gpu,ram);
    }
}

public partial class MainWindow
{
    record BoostCandidate(GameApp App,long? Ram,bool Game,string Path)
    {
        public override string ToString()=>$"{(Game?"Jogo provável · ":"")}{App}"+(Ram.HasValue?$" · {Ram} MiB":"");
    }
    GameEntry[] library=[];
    BoostCandidate[] BoostCandidates()=>GameBoost.Apps().Select(app=>{
        long? ram=null;
        bool game=false;
        string path="";
        try
        {
            using var p=Process.GetProcessById(app.Pid);
            if(p.StartTime.ToUniversalTime().Ticks==app.Started)
            {
                ram=p.WorkingSet64/1048576;
                path=p.MainModule?.FileName??"";
                game=new[]{@"\steamapps\common\",@"\Epic Games\",@"\XboxGames\",@"\MTA San Andreas",@"\FiveM.app\",@"\Riot Games\"}
                    .Any(x=>path.Contains(x,StringComparison.OrdinalIgnoreCase))
                    || new[]{"gta_sa","GTA5","tlou-ii","cs2","Minecraft.Windows","Multi Theft Auto","RDR2"}.Contains(app.Name,StringComparer.OrdinalIgnoreCase);
            }
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){}
        return new BoostCandidate(app,ram,game||library.Any(g=>g.Matches(path)),path);
    }).ToArray();

    string[] profileNames=[];
    bool ownsBoost;
    void BuildBoost()
    {
        var page=Page("Game Boost","","");
        var titleRow=Add(page,new DockPanel());
        var overlayButton=new Button{Content="Overlay     Ctrl + Alt + G",Padding=new Thickness(15,8,15,8),ToolTip="Abrir ou recolher o overlay"};
        DockPanel.SetDock(overlayButton,Dock.Right);titleRow.Children.Add(overlayButton);
        overlayButton.Click+=(_,_)=>toggleBar?.Invoke();
        titleRow.Children.Add(new TextBlock{Text="Game Booster",FontSize=26,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        var accent=Appearance.Accent;
        var muted=new SolidColorBrush(Color.FromRgb(190,186,199));
        var hero=Add(page,new Border{CornerRadius=new CornerRadius(16),Padding=new Thickness(22,18,22,18),
            Background=Appearance.Banner});
        var idleBackground=hero.Background;
        var activeBackground=new LinearGradientBrush(Color.FromRgb(12,64,49),Color.FromRgb(19,29,32),0);
        var green=new SolidColorBrush(Color.FromRgb(101,230,164));
        hero.BorderThickness=new Thickness(1);
        var head=new DockPanel();hero.Child=head;
        var emblem=new Border{Width=72,Height=72,Background=Appearance.Emblem,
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
        var mutedPanel=new StackPanel();
        var quick=new TextBlock{FontWeight=FontWeights.SemiBold,FontSize=17,Foreground=green,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8)};
        page.Children.Add(quick);
        var meters=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=3};
        page.Children.Add(meters);
        StackPanel Card(Panel parent)
        {
            var content=new StackPanel();
            Add(parent,new Border{Style=(Style)FindResource("Tile"),Child=content});
            return content;
        }
        Action<string,double?> Metric(string title,string glyph,string hint,Brush color)
        {
            var card=Card(meters);
            card.ToolTip=hint;
            var row=new DockPanel();
            card.Children.Add(row);
            row.Children.Add(new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=glyph,
                FontSize=20,Foreground=color,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center});
            row.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,Foreground=muted,FontWeight=FontWeights.SemiBold});
            var value=new TextBlock{FontSize=21,FontWeight=FontWeights.SemiBold,Text="…",HorizontalAlignment=HorizontalAlignment.Right};
            row.Children.Add(value);
            var fill=new ScaleTransform(0,1);
            card.Children.Add(new Border{Height=4,Margin=new Thickness(0,9,0,0),Background=new SolidColorBrush(Color.FromRgb(50,50,59)),
                CornerRadius=new CornerRadius(2),Child=new Border{Background=color,CornerRadius=new CornerRadius(2),RenderTransform=fill}});
            return (text,percent)=>{
                value.Text=text.Length==0?"…":text;
                fill.ScaleX=Math.Clamp(percent??(int.TryParse(text.TrimEnd('%'),out int n)?n:0),0,100)/100;
            };
        }
        int cpuUsage=0;
        var cpu=Metric("CPU","\uE950","Uso total do processador",Brushes.LightSkyBlue);
        var gpu=Metric("GPU","\uE7F4","Uso da GPU NVIDIA ou do motor gráfico mais ocupado",green);
        var ram=Metric("RAM","\uE964","Memória física em uso",Brushes.Plum);
        var live=new TextBlock{FontSize=12,Foreground=muted,TextWrapping=TextWrapping.Wrap};
        page.Children.Add(live);
        var shelf=new StackPanel{Visibility=Visibility.Collapsed};
        page.Children.Add(shelf);
        StackPanel Drawer(string title,string glyph,Panel? parent=null)
        {
            var content=new StackPanel{Margin=new Thickness(7,6,7,10)};
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=glyph,FontSize=17,
                Foreground=accent,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(1,0,12,0)});
            row.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=15});
            var drawer=new Expander{Header=row,Content=content};
            System.Windows.Automation.AutomationProperties.SetName(drawer,title);
            Add(parent??page,drawer);
            return content;
        }
        var columns=Card(page);
        var selectors=new Grid();
        selectors.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star)});
        selectors.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(3,GridUnitType.Star)});
        columns.Children.Add(selectors);
        var profiles=new StackPanel();
        var gamePick=new StackPanel{Margin=new Thickness(12,0,0,0)};
        Grid.SetColumn(gamePick,1);selectors.Children.Add(profiles);selectors.Children.Add(gamePick);
        profiles.Children.Add(new TextBlock{Text="Perfil",Foreground=muted,FontWeight=FontWeights.SemiBold});
        gamePick.Children.Add(new TextBlock{Text="Jogo",Foreground=muted,FontWeight=FontWeights.SemiBold});
        string[] modes=["Leve","Equilibrado","Desempenho","Econômico","Extremo","Inteligente","Personalizado","Só medir","Competitivo"];
        profileNames=modes;
        var profile=Add(profiles,new ComboBox{ItemsSource=modes,SelectedIndex=2});
        var gameBox=new Grid();gamePick.Children.Add(gameBox);
        var target=Add(gameBox,new ComboBox());
        var placeholder=new TextBlock{Text="Detectar ao abrir",Foreground=muted,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14,0,40,0)};
        gameBox.Children.Add(placeholder);
        var description=Add(columns,new TextBlock{FontSize=13,TextWrapping=TextWrapping.Wrap,Foreground=muted});
        var custom=Add(columns,new WrapPanel());
        var priority=Add(custom,new CheckBox{Content="Priorizar o jogo",IsChecked=true});
        var power=Add(custom,new CheckBox{Content="Usar plano Alto desempenho"});
        var settings=Drawer("Ajustes da sessão","\uE9E9",columns);
        var topLine=Add(settings,new DockPanel());
        var pilot=Add(topLine,new CheckBox{Content="Ativar automaticamente",VerticalAlignment=VerticalAlignment.Center,
            ToolTip="Ao detectar um jogo da central, aplica o perfil recomendado e restaura ao fechar. Perfis automáticos salvos têm preferência."});
        var pilotState=Add(topLine,new TextBlock{VerticalAlignment=VerticalAlignment.Center,Foreground=muted,TextWrapping=TextWrapping.Wrap});
        var quiet=Add(settings,new CheckBox{Content="Silenciar notificações do Windows"});
        var overlay=Add(settings,new CheckBox{Content="Mostrar painéis fixados ao iniciar o jogo",ToolTip="Usa o painel compacto quando não houver painéis fixados."});
        var auto=Add(settings,new CheckBox{Content="Restaurar ao fechar o jogo",IsChecked=true});
        var background=new StackPanel();
        settings.Children.Add(background);
        var count=Add(background,new TextBlock{FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        var tools=Bar(background);
        var toggle=Add(tools,new Button{Content="Marcar todos",Padding=new Thickness(12,8,12,8)});

        var list=new StackPanel();
        var scroll=new ScrollViewer{MaxHeight=200,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        scroll.Content=list;background.Children.Add(scroll);
        LabelLine(background,"Os marcados cedem prioridade de CPU ao jogo. Eles continuam abertos e podem responder mais devagar.");
        var selected=new HashSet<GameApp>();
        BoostCandidate[] all=[];
        GameApp? Target()=>profile.SelectedIndex==0?null:(target.SelectedItem as BoostCandidate)?.App;
        void Count()
        {
            placeholder.Visibility=target.SelectedItem==null?Visibility.Visible:Visibility.Collapsed;
            placeholder.Text=profile.SelectedIndex switch{0=>"Sem jogo",2=>"Detectar ao abrir",_=>"Selecione uma janela"};
            int total=all.Count(x=>x.App!=Target()&&!gaming.Protected(x.App.Name));
            count.Text=$"Segundo plano  ·  {selected.Count} de {total}";
            toggle.IsEnabled=total>0;
            toggle.Content=total>0 && selected.Count==total?"Desmarcar todos":"Marcar todos";
            hint.Text=profile.SelectedIndex==0?"Marque aplicativos em segundo plano.":
                Target() is GameApp game?$"Jogo selecionado · {game.Name}":
                profile.SelectedIndex==2?"Ative agora ou escolha um jogo aberto.":"Selecione um jogo aberto.";
        }
        bool Suggest(BoostCandidate c)=>!gaming.Protected(c.App.Name)&&!c.Game && c.App.Name.ToLowerInvariant() is
            "chrome" or "msedge" or "firefox" or "opera" or "brave" or "spotify" or "teams" or "ms-teams" or "onedrive" or "code";
        void Render()
        {
            list.Children.Clear();
            selected.RemoveWhere(app=>gaming.Protected(app.Name));
            if(Target() is GameApp game)selected.Remove(game);
            Count();
            if(!all.Any(c=>c.App!=Target()))LabelLine(list,"Nenhuma outra janela com prioridade normal disponível.");
            foreach(var c in all.Where(c=>c.App!=Target()).OrderByDescending(c=>c.Ram))
            {
                bool locked=gaming.Protected(c.App.Name);
                var check=Add(list,new CheckBox{Content=c+(locked?"  |  Protegido":""),IsEnabled=!locked,IsChecked=selected.Contains(c.App)});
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
        void Mode()
        {
            int mode=profile.SelectedIndex;
            description.Text=mode switch{
                0=>"Reduz a prioridade dos marcados, sem priorizar um jogo.",
                1=>"Prioriza o jogo e mantém o plano atual.",
                2=>"Prioriza o jogo e ativa Alto desempenho. O consumo de energia aumenta.",
                3=>"Usa Economia de energia. Pode reduzir FPS.",
                4=>"Alto desempenho e redução de prioridade dos aplicativos sugeridos, mesmo sem marcação.",
                5=>"Ajusta aplicativos sugeridos conforme a carga de CPU, GPU, RAM e VRAM. Escolhe o plano inicial pela bateria e pelo uso do PC.",
                8=>"Prioriza o jogo, reduz a prioridade dos aplicativos sugeridos e usa Alto desempenho com controle térmico.",
                6=>"Combine os ajustes abaixo com a seleção de segundo plano.",
                _=>"Registra uma partida sem alterar prioridades, energia ou notificações."};
            target.IsEnabled=auto.IsEnabled=mode!=0;
            quiet.IsEnabled=background.IsEnabled=mode!=7;
            custom.Visibility=mode==6?Visibility.Visible:Visibility.Collapsed;
            if(settings.Parent is Expander drawer){
                if(mode==0)drawer.IsExpanded=true;
                else if(!drawer.IsKeyboardFocusWithin)drawer.IsExpanded=false;
            }
            Render();
        }
        profile.SelectionChanged+=(_,_)=>Mode();
        Mode();
        target.SelectionChanged+=(_,_)=>Render();
        toggle.Click+=(_,_)=>{
            var available=all.Where(x=>x.App!=Target()&&!gaming.Protected(x.App.Name)).Select(x=>x.App).ToArray();
            if(selected.Count==available.Length)selected.Clear();
            else selected.UnionWith(available);
            Render();
        };
        Local(tools,"Atualizar lista",()=>{Load(BoostCandidates());return $"{all.Length} janelas disponíveis.";});
        Render();

        Local(tools,"Sugerir",()=>{
            selected.UnionWith(all.Where(c=>Suggest(c)&&c.App!=Target()).Select(c=>c.App));Render();
            return "Navegadores, mídia e ferramentas conhecidas. Revise antes de ativar.";
        });
        var stats=new StackPanel();
        page.Children.Add(stats);
        var display=Add(mutedPanel,new ComboBox{ItemsSource=new[]{"Compacto","Detalhado"},SelectedIndex=0,Width=158,
            HorizontalAlignment=HorizontalAlignment.Left,ToolTip="Exibição do painel e do histórico"});
        bool Compact()=>display.SelectedIndex==0;
        var frameText=Add(stats,new TextBlock{Text="FPS e 1% low disponíveis durante a partida com PresentMon.",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        var sensorText=Add(stats,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var advice=Add(stats,new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=muted});
        var fpsMessage=Add(stats,new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=muted,Visibility=Visibility.Collapsed});
        var memoryText=Add(stats,new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=muted});
        var utilities=Bar(stats);
        var authorize=Add(utilities,new Button{Content="Autorizar FPS",Visibility=Visibility.Collapsed,
            ToolTip="Pedir permissão ao Windows para medir os quadros DirectX desta partida."});
        string brief="",full="";
        bool warningActive=false;
        void DisplayReadings()
        {
            bool small=Compact();
            frameText.Visibility=sensorText.Visibility=live.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            advice.Visibility=small&&!warningActive?Visibility.Collapsed:Visibility.Visible;
            memoryText.Visibility=small&&!warningActive?Visibility.Collapsed:Visibility.Visible;
            quick.Visibility=small&&quick.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            RenderHud();
        }
        DisplayReadings();
        var games=Drawer("Meus jogos","\uE7FC");
        var history=Drawer("Partidas e relatórios","\uE9D2");
        var more=Drawer("Ferramentas e preferências","\uE713");
        var overlaySettings=Drawer("Overlay e painel compacto","\uE7F4",more);
        LabelLine(overlaySettings,"Exibição dos dados e do histórico");
        overlaySettings.Children.Add(mutedPanel);
        var extras=Bar(overlaySettings);
        Local(extras,"Minimizar na bandeja",()=>{ToTray();return "Clique duas vezes no ícone para voltar.";});
        Local(extras,"Modo flutuante",()=>{
            gameBar?.Close();compactFloat=true;ShowHud(true);RenderHud();ToTray();
            return "Clique duas vezes na bandeja para voltar.";
        });
        Local(extras,"Painel compacto",()=>{gameBar?.Close();ShowHud(hud==null);return "Painel para jogos em janela ou sem bordas.";});
        var reportCard=Add(history,new TextBlock{TextWrapping=TextWrapping.Wrap,LineHeight=22});
        var gameList=Add(games,new ComboBox());
        gameList.IsTextSearchEnabled=true;
        var useSuggestion=Add(games,new Button{Content="Usar perfil sugerido",HorizontalAlignment=HorizontalAlignment.Left});
        var suggestion=Add(columns,new Button{Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(10,5,10,5)});
        var banner=Add(games,new DockPanel());
        var cover=Add(banner,new Image{Width=100,Height=120,Stretch=Stretch.Uniform});
        var gameInfo=Add(banner,new TextBlock{TextWrapping=TextWrapping.Wrap,LineHeight=23,VerticalAlignment=VerticalAlignment.Center});
        cover.IsVisibleChanged+=(_,_)=>{if(cover.IsVisible&&gameList.SelectedItem is GameEntry item)_=Artwork(cover,item);};
        var playBar=Bar(games);
        var ruleText=Add(games,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var automatic=Add(games,new CheckBox{Content="Ativar o perfil salvo ao detectar este jogo e restaurar ao sair"});
        var commands=Bar(games);
        LabelLine(games,"Salve o perfil e as opções da sessão acima. A ativação automática não fecha programas. A seleção manual de janelas vale só para a partida atual.");
        var maintenance=Drawer("Aplicativos e Windows","\uECAA",more);

        Maintenance(maintenance,()=>selected.Where(a=>!gaming.Protected(a.Name)).ToArray());
        var networkPanel=Drawer("Rede e estabilidade","\uE968",more);
        var benchmark=Drawer("Comparar partidas","\uE9D9",history);
        LabelLine(benchmark,"Escolha duas partidas do mesmo jogo. Para uma comparação útil, mantenha a mesma cena e as mesmas configurações.");
        var left=Add(benchmark,new ComboBox());
        var right=Add(benchmark,new ComboBox());
        var comparison=Add(benchmark,new TextBlock{TextWrapping=TextWrapping.Wrap,LineHeight=23});
        void Compare(){
            if(left.SelectedItem is GameLog a && right.SelectedItem is GameLog b)
                comparison.Text=ReferenceEquals(a,b)?"Escolha duas sessões diferentes.":Benchmark.Compare(a,b);
            else comparison.Text="Grave pelo menos duas sessões do mesmo jogo.";
        }
        left.SelectionChanged+=(_,_)=>Compare();
        right.SelectionChanged+=(_,_)=>Compare();
        var onlySelected=Add(history,new CheckBox{Content="Filtrar pelo jogo selecionado na central"});
        var reports=Add(history,new StackPanel());
        bool active=false;
        GameEntry? requested=null;
        GameEntry[] stores=[];
        var detected=new List<GameEntry>();
        GameData data;
        bool writable=true;
        try{data=GameData.Load();}catch(Exception){writable=false;data=new();LabelLine(games,"Não foi possível ler games.json. Gravação suspensa para preservar seus dados.");}
        void SaveData()
        {
            if(!writable)throw new InvalidOperationException("Arquivo de perfis indisponível.");
            data.Save();
        }
        gaming=data;saveGaming=SaveData;
        var protectedPanel=Drawer("Aplicativos protegidos","\uE72E",background);
        LabelLine(protectedPanel,"Nomes dos processos separados por vírgula. Não entram nos ajustes de segundo plano.");
        var protectedNames=Add(protectedPanel,new TextBox{Text=string.Join(", ",data.ProtectedApps),TextWrapping=TextWrapping.Wrap});
        Local(protectedPanel,"Salvar lista",()=>{
            if(active)return "Encerre a sessão antes de alterar a lista.";
            data.ProtectedApps=protectedNames.Text.Split([',',';','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Select(n=>n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?n[..^4]:n)
                .Where(n=>n.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            SaveData();Render();return "Lista de proteção atualizada.";
        });
        var launchViaStore=Add(games,new CheckBox{Content="Usar o launcher da loja quando disponível",IsChecked=data.UseStore});
        launchViaStore.Click+=(_,_)=>{data.UseStore=launchViaStore.IsChecked==true;saveGaming();};
        var ultra=Add(settings,new CheckBox{Content="Monitoramento ultraleve",IsChecked=data.LightMonitoring,
            ToolTip="Amostras a cada 5 segundos, sem varredura de aplicativos ou coleta de clocks. O controle térmico ativo mantém a frequência normal."});
        ultra.Click+=(_,_)=>{
            bool old=data.LightMonitoring;data.LightMonitoring=ultra.IsChecked==true;
            try{SaveData();}catch(Exception ex){data.LightMonitoring=old;ultra.IsChecked=old;output.Text=ex.Message;}
        };
        Recommendation Suggestion(GameEntry g)=>Autopilot.Choose(data.History,g,modes,data.Targets.GetValueOrDefault(g.Path,60),
            System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline,
            low:MemoryInfo.Read()?.Low==true);
        void OfferProfile(){
            suggestion.Visibility=Visibility.Collapsed;
            if(target.SelectedItem is not BoostCandidate {Game:true} selectedGame)return;
            var entry=library.FirstOrDefault(g=>g.Matches(selectedGame.Path))??new GameEntry(selectedGame.App.Name,"Em execução",selectedGame.Path,true);
            var advice=Suggestion(entry);
            if(profile.SelectedIndex==advice.Mode)return;
            suggestion.Content="Usar "+modes[advice.Mode]+" para "+selectedGame.App.Name;
            suggestion.ToolTip=advice.Reason;suggestion.Tag=advice.Mode;suggestion.Visibility=Visibility.Visible;
        }
        suggestion.Click+=(_,_)=>{if(suggestion.Tag is int mode)profile.SelectedIndex=mode;};
        target.SelectionChanged+=(_,_)=>OfferProfile();
        profile.SelectionChanged+=(_,_)=>OfferProfile();
        useSuggestion.Click+=(_,_)=>{
            if(gameList.SelectedItem is not GameEntry g)return;
            var choice=Suggestion(g);profile.SelectedIndex=choice.Mode;
            if(all.FirstOrDefault(x=>g.Matches(x.Path)) is {} open)target.SelectedItem=open;
            output.Text=modes[choice.Mode]+" | "+choice.Reason;
        };
        bool scanned=false;
        void SyncPilot(){
            pilot.IsChecked=data.Autopilot;
            pilotState.Text=data.Autopilot?"Monitorando jogos da central":"Seleção manual ou por perfil salvo";
        }
        SyncPilot();
        pilot.Click+=async (_,_)=>{
            bool before=data.Autopilot;
            try{
                data.Autopilot=pilot.IsChecked==true;
                SaveData();SyncPilot();
                if(data.Autopilot)await LoadLibrary();
                if(ownsBoost)pilotState.Text="Alteração válida para a próxima partida";
            }catch(Exception ex){data.Autopilot=before;SyncPilot();output.Text=ex.Message;}
        };
        NetworkTools(networkPanel,data,SaveData);
        ConfigureHud(overlaySettings,data,SaveData);
        history.IsVisibleChanged+=(_,_)=>{if(history.IsVisible)Reports();};
        onlySelected.Click+=(_,_)=>Reports();
        void Reports()
        {
            if(!history.IsVisible)return;
            var logs=data.History.AsEnumerable().Reverse().ToArray();
            if(logs.FirstOrDefault() is {} recent){
                reportCard.Text=GameSummaryText.Report(recent);
                reportCard.Visibility=Visibility.Visible;
            }else reportCard.Visibility=Visibility.Collapsed;
            left.ItemsSource=logs;right.ItemsSource=logs;
            right.SelectedItem=logs.FirstOrDefault();
            left.SelectedItem=logs.Skip(1).FirstOrDefault(x=>x.Title==logs[0].Title);
            Compare();
            reports.Children.Clear();
            if(onlySelected.IsChecked==true&&gameList.SelectedItem is GameEntry chosen&&!logs.Any(h=>Autopilot.Matches(h,chosen)))LabelLine(reports,"Sem partidas deste jogo.");
            if(data.History.Count==0)LabelLine(reports,"Use Só medir e depois jogue com um perfil para comparar as sessões.");
            foreach(var r in logs.Where(h=>onlySelected.IsChecked!=true||gameList.SelectedItem is GameEntry selectedGame&&Autopilot.Matches(h,selectedGame)).Take(40)){
                var duration=TimeSpan.FromSeconds(r.Seconds);
                string time=duration.TotalHours>=1?$"{(int)duration.TotalHours}h {duration.Minutes:00}min":
                    duration.TotalMinutes>=1?$"{duration.Minutes}min {duration.Seconds:00}s":$"{duration.Seconds}s";
                var summary=Compact()?new List<string>{r.Title}:new List<string>{r.Start.LocalDateTime.ToString("dd/MM HH:mm"),r.Title,r.Mode,time};
                var usage=new List<string>();
                if(r.CpuUsage.HasValue)usage.Add($"CPU {r.CpuUsage:F0}%");
                if(r.GpuUsage.HasValue)usage.Add($"GPU {r.GpuUsage:F0}%");
                if(Compact()){
                    summary.AddRange(usage);
                    if(r.RamPeak.HasValue)summary.Add($"RAM máx. {r.RamPeak:F1} GiB");
                    if(r.CpuPeak.HasValue)summary.Add($"CPU {r.CpuPeak:F0} °C");
                }
                if(r.Average>0)summary.Add($"{r.Average:F0} FPS");
                if(r.GpuPeak.HasValue)summary.Add($"GPU máx. {r.GpuPeak:F0} °C");
                var details=new List<string>{r.Start.LocalDateTime.ToString("g")+"   ·   "+duration.ToString("g")};
                details.Add(r.Mode);
                if(r.DisplayDriver!=null)details.Add("Driver gráfico | "+r.DisplayDriver);
                foreach(var insight in new[]{GameInsights.Diagnosis(r),GameInsights.Compare(data.History,r)})
                    if(insight.Length>0)details.Add(insight);
                if(usage.Count>0)details.Add("Uso médio    "+string.Join("    ",usage));
                if(r.Average>0)details.Add($"FPS médio {r.Average:F1}"+(r.Low.HasValue?$"   ·   1% low {r.Low:F1}":""));
                else details.Add("FPS não registrado");
                var peaks=new List<string>();
                if(r.CpuPeak.HasValue)peaks.Add($"CPU {r.CpuPeak:F0} °C");
                if(r.GpuPeak.HasValue)peaks.Add($"GPU {r.GpuPeak:F0} °C");
                if(r.RamPeak.HasValue)peaks.Add($"RAM {r.RamPeak:F1} GiB");
                if(r.VramPeak.HasValue)peaks.Add($"VRAM {r.VramPeak:F0} MiB");
                if(peaks.Count>0)details.Add("Picos   ·   "+string.Join("   ·   ",peaks));
                if(r.SlowFrames.HasValue)details.Add($"Quadros acima de 50 ms    {r.SlowFrames}");
                if(r.Thermal.HasValue)details.Add("Limitação térmica da GPU    "+(r.Thermal.Value?"Detectada":"Não observada"));
                if(r.Apps.Length>0)details.Add("Prioridade reduzida   ·   "+string.Join(", ",r.Apps));
                if(!string.IsNullOrWhiteSpace(r.Network))details.Add("Rede   ·   "+r.Network);
                var entry=new Expander{
                    Header=new TextBlock{Text=string.Join("     ",summary),TextWrapping=TextWrapping.Wrap},
                    Content=new TextBlock{Text=string.Join("\n",details),Foreground=muted,Margin=new Thickness(28,4,0,8),TextWrapping=TextWrapping.Wrap},
                    Margin=new Thickness(0,3,0,3)};
                var content=new StackPanel();
                var firstLine=(TextBlock)entry.Content;
                entry.Content=content;content.Children.Add(firstLine);
                bool drawn=false;
                entry.Expanded+=(_,_)=>{if(!drawn){Review(content,r);drawn=true;}};
                reports.Children.Add(entry);
            }
        }
        Reports();
        display.SelectionChanged+=(_,_)=>{DisplayReadings();Reports();};
        var imported=Add(history,new TextBlock{TextWrapping=TextWrapping.Wrap});
        ButtonFor(Bar(history),"Analisar CSV do PresentMon",async ()=>{
            var file=new Microsoft.Win32.OpenFileDialog{Filter="Captura PresentMon|*.csv"};
            if(file.ShowDialog()!=true)return "Cancelado.";
            var stats=await Task.Run(()=>FrameStats.FromCsv(File.ReadLines(file.FileName)));
            var (avg,low,ms)=stats.Read();
            imported.Text=$"FPS médio {avg:F0}"+(low.HasValue?$"    1% low {low:F0}":"")+$"    Últimos quadros {ms:F1} ms";
            imported.Text+="    "+stats.Range();
            return "Captura analisada localmente.";
        });
        GameRule Rule()=>new(profile.SelectedIndex,automatic.IsChecked==true,quiet.IsChecked==true,power.IsChecked==true,priority.IsChecked==true,overlay.IsChecked==true);
        var targets=new[]{60,90,120,144};
        var goal=Add(playBar,new ComboBox{ItemsSource=targets.Select(t=>$"Meta de {t} FPS").ToArray(),MinWidth=140});
        goal.SelectionChanged+=(_,_)=>{
            if(gameList.SelectedItem is not GameEntry g||goal.SelectedIndex<0)return;
            int target=targets[goal.SelectedIndex];
            if(data.Targets.GetValueOrDefault(g.Path,60)==target)return;
            data.Targets[g.Path]=target;
            try{SaveData();gameInfo.Text=GameSummary(data,g);}catch(Exception ex){output.Text=ex.Message;}
        };
        var gameOverlay=Drawer("Métricas deste jogo","\uE7F4",games);
        LabelLine(gameOverlay,"A posição e o tamanho dos painéis são salvos ao editar o overlay no jogo. Desmarque todas as métricas para usar o padrão.");
        var metricRow=Bar(gameOverlay);
        var gameFields=new Dictionary<HudMetric,CheckBox>();
        foreach(var (field,name) in Fields){
            var box=Add(metricRow,new CheckBox{Content=name});
            gameFields[field]=box;
            box.Click+=(_,_)=>{
                if(gameList.SelectedItem is not GameEntry selectedGame)return;
                var mask=gameFields.Where(pair=>pair.Value.IsChecked==true).Aggregate((HudMetric)0,(m,pair)=>m|pair.Key);
                if(mask==0)data.GameMetrics.Remove(selectedGame.Path);else data.GameMetrics[selectedGame.Path]=mask;
                try{SaveData();gameBar?.ApplyPresentation();RenderHud();}catch(Exception ex){output.Text=ex.Message;}
            };
        }
        var minimal=Add(overlaySettings,new CheckBox{Content="Resumir automaticamente durante a partida",IsChecked=data.AutoMinimal});
        minimal.Click+=(_,_)=>{
            data.AutoMinimal=minimal.IsChecked==true;
            try{SaveData();gameBar?.ApplyPresentation();RenderHud();}catch(Exception ex){output.Text=ex.Message;}
        };
        void Inspect()
        {
            useSuggestion.IsEnabled=gameList.SelectedItem!=null&&!GameBoost.Pending;
            if(gameList.SelectedItem is not GameEntry g){gameInfo.Text="";cover.Source=null;cover.Tag=null;return;}
            foreach(var (field,box) in gameFields)box.IsChecked=data.GameMetrics.GetValueOrDefault(g.Path).HasFlag(field);
            goal.SelectedIndex=Math.Max(0,Array.IndexOf(targets,data.Targets.GetValueOrDefault(g.Path,60)));
            gameInfo.Text=GameSummary(data,g);
            cover.Source=null;cover.Tag=null;cover.Width=0;
            if(cover.IsVisible)_=Artwork(cover,g);
            if(onlySelected.IsChecked==true)Reports();
            var saved=data.Rules.GetValueOrDefault(g.Path);
            var rec=Suggestion(g);useSuggestion.Content="Usar perfil "+modes[rec.Mode];useSuggestion.ToolTip=rec.Reason;
            automatic.IsChecked=saved?.Auto==true;
            ruleText.Text=g.Path+"\n"+(saved==null?"Sem perfil salvo":modes[saved.Mode]+(saved.Auto?" · automático":" · manual"));
        }
        gameList.SelectionChanged+=(_,_)=>Inspect();
        void UpdateLibrary(string? path=null)
        {
            library=data.Added.Concat(stores).Concat(detected).DistinctBy(g=>g.Path,StringComparer.OrdinalIgnoreCase).ToArray();
            gameList.ItemsSource=library.OrderByDescending(x=>data.Favorites.Contains(x.Path)).ThenBy(x=>x.Title).ToArray();
            gameList.SelectedItem=library.FirstOrDefault(g=>g.Path==path)??gameList.Items.Cast<GameEntry>().FirstOrDefault();
            Shelf(shelf,gameList,(Expander)games.Parent,PlayFromCard);
            if(library.Length==0)ruleText.Text="Nenhum jogo detectado. Adicione o executável.";
        }
        async Task<string> DiscoverGames()
        {
            stores=await Task.Run(GameData.Discover);
            UpdateLibrary((gameList.SelectedItem as GameEntry)?.Path);
            return $"{library.Length} jogos encontrados.";
        }

        async Task LoadLibrary(){
            if(scanned)return;
            scanned=true;
            try{await DiscoverGames();}catch(Exception ex){scanned=false;ruleText.Text=ex.Message;}
        }
        page.IsVisibleChanged+=async (_,_)=>{if(page.IsVisible)await LoadLibrary();};
        UpdateLibrary();
        ButtonFor(commands,"Buscar jogos",DiscoverGames);
        Local(commands,"Adicionar EXE",()=>{
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Executável de jogo|*.exe"};
            if(dialog.ShowDialog()!=true)return "Cancelado.";
            string path=dialog.FileName;
            if(!data.Added.Any(g=>g.Path==path))data.Added.Add(new(Path.GetFileNameWithoutExtension(path),"Manual",path,true));
            SaveData();UpdateLibrary(path);return "Jogo cadastrado. Nenhum executável foi iniciado.";
        });
        Local(commands,"Salvar perfil",()=>{
            var game=Pick<GameEntry>(gameList);
            var rule=Rule();
            if(rule.Mode==0)return "Leve depende de uma seleção manual de aplicativos. Escolha outro perfil.";
            if(rule.Auto && !Ask($"Ativar {modes[rule.Mode]} automaticamente para {game.Title}?\n{description.Text}\nOs ajustes serão restaurados ao sair do jogo."))return "Cancelado.";
            data.Rules[game.Path]=rule;SaveData();Inspect();return "Perfil salvo.";
        });
        Local(commands,"Carregar perfil",()=>{
            var g=Pick<GameEntry>(gameList);
            if(!data.Rules.TryGetValue(g.Path,out var r))return "Nenhum perfil salvo.";
            profile.SelectedIndex=r.Mode;quiet.IsChecked=r.Quiet;power.IsChecked=r.Power;priority.IsChecked=r.Priority;overlay.IsChecked=r.Overlay;
            return "Perfil carregado.";
        });
        Local(commands,"Remover perfil",()=>{
            var g=Pick<GameEntry>(gameList);
            data.Rules.Remove(g.Path);data.Added.RemoveAll(x=>x.Path==g.Path);SaveData();UpdateLibrary();Inspect();
            return "Perfil removido. Os arquivos do jogo foram preservados.";
        });
        var meter=new BoostMeter();
        var sensors=new Sensors();
        Task<string?>? driverQuery=null;
        DateTime vramNotice=DateTime.MinValue;
        string session="",title="",usedMode="",traffic="";
        string[] affected=[];
        double? cpuPeak=null,gpuPeak=null,ramPeak=null,vramPeak=null;
        double cpuSum=0,gpuSum=0;
        int cpuSamples=0,gpuSamples=0;
        var adaptive=new AdaptivePolicy();
        GameApp[] dynamicApps=[];
        bool? limited=null;
        var trend=new Queue<long>();
        Frames? frames=null;
        GameApp? watching=null,playing=null,skip=null;
        WindowsTools(maintenance,()=>selected.Where(a=>!data.Protected(a.Name)&&a!=Target()&&a!=playing&&usedMode!="Só medir").ToArray());
        TrafficActions(networkPanel,()=>playing);
        GraphicsTools(Drawer("Gráficos e compatibilidade","\uE7F8",more),()=>playing??Target(),gameList);
        void UpdateCapture()
        {
            bool missing=frames!=null && frames.Summary(true)=="";
            authorize.Visibility=missing && !frames!.Requesting?Visibility.Visible:Visibility.Collapsed;
            fpsMessage.Visibility=missing && Compact()?Visibility.Visible:Visibility.Collapsed;
            if(frames!=null){
                fpsMessage.Text=frames.CaptureStatus;
                frameText.Text=frames.Summary();
            }
        }
        display.SelectionChanged+=(_,_)=>UpdateCapture();
        authorize.Click+=(_,_)=>{
            if(frames==null || playing==null)return;
            frames.Authorize(playing);
            UpdateCapture();
        };
        bool first=true,reading=false,waitingGame=false,detecting=false,restoreOnExit=false;
        DateTimeOffset started=default;
        int generation=0;
        var existing=new HashSet<GameApp>();
        DateTime nextAlert=DateTime.MinValue;
        DateTime nextFpsAlert=DateTime.MinValue,nextHeatNotice=DateTime.MinValue;
        DateTime nextRead=DateTime.MinValue,nextList=DateTime.MinValue,nextDetection=DateTime.MinValue;
        void Status()
        {
            bool pending=GameBoost.Pending;
            Count();
            useSuggestion.IsEnabled=!pending&&gameList.SelectedItem!=null;
            hint.Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            columns.Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            if(active!=(hero.Background==activeBackground)&&page.IsVisible&&!data.LightMonitoring&&SystemParameters.ClientAreaAnimation){
                Reveal(hero,230);
                if(active&&data.Glow>0){
                    var effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=0,BlurRadius=24,Color=green.Color,Opacity=0};
                    hero.Effect=effect;
                    var flash=new System.Windows.Media.Animation.DoubleAnimation(.75*data.Glow/100d,0,TimeSpan.FromMilliseconds(560));
                    flash.Completed+=(_,_)=>{if(hero.Effect==effect)hero.Effect=null;};
                    effect.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty,flash);
                }
            }
            hero.Background=active?activeBackground:idleBackground;
            emblem.Background=active?activeIcon:idleIcon;
            hero.BorderBrush=emblem.BorderBrush=caption.Foreground=active?green:accent;
            state.Foreground=active?Brushes.Aquamarine:Brushes.White;
            caption.Text=active?"SESSÃO ATIVA":"SESSÃO DE JOGO";
            state.Text=pending?(active?session:"Restauração pendente"):"Pronto para jogar";
            actions.Children[0].Visibility=pending?Visibility.Collapsed:Visibility.Visible;
            actions.Children[1].Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        }
        GameExit? exitWatch=null;
        string? gamePath=null;
        async Task CheckExit(GameLog log){
            try{
                await Task.Delay(3500,stop.Token);
                var result=await Task.Run(()=>GameExit.Diagnose(log.Exit!));
                int at=data.History.IndexOf(log);
                if(at<0||stop.IsCancellationRequested)return;
                data.History[at]=log with{Exit=result};
                SaveData();Reports();
                if(result.Failure)output.Text="Possível falha em "+log.Title+". Confira o histórico.";
            }catch(OperationCanceledException){}catch(Exception ex){LogFailure("Diagnóstico da partida",ex);}
        }
        SessionRecorder? recorder=null;
        bool manageHeat=false,showSavedPins=false;
        void Record(BoostCandidate game)
        {
            sessionPid=game.App.Pid;nextFpsAlert=DateTime.MinValue;
            exitWatch?.Dispose();exitWatch=new(game.App);
            gamePath=library.FirstOrDefault(x=>x.Matches(game.Path))?.Path??game.Path;
            overlayGamePath=gamePath;
            playing=game.App;
            watching=restoreOnExit?playing:null;
            title=library.FirstOrDefault(x=>x.Matches(game.Path))?.Title??game.App.Name;
            driverQuery=Task.Run(ReadDisplayDrivers);
            vramNotice=DateTime.MinValue;
            started=DateTimeOffset.Now;
            cpuPeak=gpuPeak=ramPeak=vramPeak=null;
            cpuSum=gpuSum=cpuSamples=gpuSamples=0;
            limited=null;trend.Clear();adaptive=new();
            recorder=new(manageHeat);
            frames=new Frames(game.App.Pid);
            UpdateCapture();
            session=$"{usedMode} · {title} · {affected.Length} em segundo plano";
            if(gameBar is {Editing:true})gameBar.SessionKey(gamePath);
            else if(showSavedPins){
                gameBar?.Close();
                ShowHud(false);
                var key=data.Panels.ContainsKey(gamePath)?gamePath:"default";
                if(data.Panels.GetValueOrDefault(key)?.Values.Any(w=>w is {Open:true,Pin:true})==true)OpenOverlay(true);
                if(gameBar==null)ShowHud(true);
            }
        }
        void Finish()
        {
            sessionPid=0;overlayGamePath=null;manageHeat=false;
            if(gameBar is {Editing:false})gameBar.Close();
            endTraffic?.Set();
            ResumeApps();
            if(frames==null)return;
            var (avg,low,_)=frames.Stats.Read();
            int? slow=avg.HasValue?frames.Stats.SlowFrames:null;
            var exit=exitWatch?.Read();exitWatch?.Dispose();exitWatch=null;
            var analysis=recorder?.Finish(frames.Stats);recorder=null;
            frames.Dispose();frames=null;UpdateCapture();
            readings.Clear();quick.Text=brief=full=hudWarning=hudCompact="";hudLines=["","",""];hudTimes=[];DisplayReadings();
            data.History.Add(new(started,title,usedMode,(int)(DateTimeOffset.Now-started).TotalSeconds,affected,avg,low,cpuPeak,gpuPeak,ramPeak,vramPeak,traffic,cpuSamples>0?cpuSum/cpuSamples:null,gpuSamples>0?gpuSum/gpuSamples:null,slow,limited,analysis,exit,gamePath,driverQuery is {IsCompletedSuccessfully:true}?driverQuery.Result:null));
            Notify(GameSummaryText.Report(data.History[^1]));
            if(exit!=null&&!stop.IsCancellationRequested)_=CheckExit(data.History[^1]);
            try{SaveData();Shelf(shelf,gameList,(Expander)games.Parent,PlayFromCard);Reports();if(gameList.SelectedItem is GameEntry latest)gameInfo.Text=GameSummary(data,latest);}catch(Exception ex){live.Text="Falha ao salvar histórico · "+ex.Message;}
            frameText.Text="Última sessão · "+title+(avg>0?$" · {avg:F0} FPS":"");
        }
        finishRecord=Finish;
        string Restore()
        {
            ResumeApps();
            GameBoost.End();
            skip=playing??skip;playing=watching=null;
            ownsBoost=active=waitingGame=false;generation++;first=true;
            Finish();ShowHud(false);Status();
            return "Sessão encerrada. Ajustes restaurados quando ainda sob controle do Game Booster.";
        }
        string Begin(BoostCandidate? game,GameRule rule,BoostCandidate[] windows,bool automaticStart)
        {
            int mode=rule.Mode;
            if(game!=null && !GameBoost.Running(game.App))return "O jogo já fechou. Atualize a lista.";
            if(mode is <0 or >8 || (mode!=2 && mode!=0 && game==null))return "Selecione um jogo aberto.";
            bool battery=System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline;
            bool pressure=Sensors.Memory().Usage>=80;
            bool high=mode is 2 or 4 or 8 || (mode==6&&rule.Power) ||
                (mode==5 && !battery && (pressure || cpuUsage>=70));
            bool saver=mode==3 || mode==5&&battery;
            bool prioritize=mode is 1 or 2 or 4 or 5 or 8 || mode==6&&rule.Priority;
            var apps=automaticStart||mode==7?new HashSet<GameApp>():selected.ToHashSet();
            if(mode is 4 or 8)apps.UnionWith(windows.Where(Suggest).Select(c=>c.App));
            var dynamicSet=mode==5?windows.Where(c=>Suggest(c)&&c.App!=game?.App&&!apps.Contains(c.App)).Select(c=>c.App).ToArray():Array.Empty<GameApp>();
            apps.RemoveWhere(app=>data.Protected(app.Name));
            if(game!=null)apps.Remove(game.App);
            if(mode==0&&apps.Count==0)return "Marque ao menos um aplicativo.";
            var message=$"{modes[mode]} · {game?.App.Name??(mode==0?"Segundo plano":"Aguardar jogo")}\n"+
                (high?"Alto desempenho · maior consumo\n":saver?"Economia de energia\n":"Plano atual\n")+
                (rule.Quiet&&mode!=7?"Silenciar notificações\n":"")+string.Join("\n",apps.Select(a=>"Reduzir prioridade · "+a));
            if(high)message+="\nControle térmico automático com retorno ao plano Alto desempenho após resfriar.";
            if(dynamicSet.Length>0)message+="\nAjuste adaptativo de CPU · "+string.Join(", ",dynamicSet.Select(a=>a.Name));
            var preflight=MemoryInfo.Read();
            if(preflight?.Low==true)message+="\nPouca memória disponível. "+preflight;
            if(!automaticStart){
                var question=message+"\nAplicar nesta sessão?";
                if(!(gameBar is {Editing:true}?gameBar.Confirm(question):Ask(question)))return "Cancelado.";
            }
            try{
                try{GameBoost.Begin(prioritize?game?.App:null,apps,high,saver,rule.Quiet&&mode!=7,game!=null);}
                catch(InvalidOperationException ex)when(automaticStart&&game!=null&&(high||saver)&&!GameBoost.Pending&&ex.Message.StartsWith("Plano indisponível")){
                    GameBoost.Begin(game.App,[],false,observe:true);
                    mode=1;high=false;apps.Clear();dynamicSet=[];
                    pilotState.Text="Plano indisponível. Perfil Equilibrado com a energia atual.";
                }
                generation++;
                restoreOnExit=automaticStart||auto.IsChecked==true;
                ownsBoost=active=true;
                waitingGame=game==null&&mode==2;
                existing=windows.Select(x=>x.App).ToHashSet();
                manageHeat=high;showSavedPins=rule.Overlay;
                dynamicApps=dynamicSet;
                affected=apps.Select(a=>a.Name).ToArray();
                usedMode=modes[mode];
                session=waitingGame?"Desempenho · aguardando jogo":$"Leve · {apps.Count} em segundo plano";
                if(game!=null)Record(game);
                if(game==null&&rule.Overlay&&gameBar==null)ShowHud(true);
                return session;
            }finally{Status();}
        }
        GameRule? requestedRule=null;
        DateTime expires=DateTime.MinValue,refreshStores=DateTime.UtcNow.AddMinutes(2);
        string Play(GameEntry g){
            if(active||GameBoost.Pending)return "Restaure a sessão atual primeiro.";
            var rule=data.Rules.GetValueOrDefault(g.Path)??(data.Autopilot?
                new GameRule(Autopilot.Choose(data.History,g,modes,data.Targets.GetValueOrDefault(g.Path,60),
                    System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline,
                    false,MemoryInfo.Read()?.Low==true).Mode,true,false,false,true,false):Rule());
            if(requested!=null)return "Cancele a espera pelo jogo anterior primeiro.";
            if(rule.Mode==0)return "Selecione um perfil para o jogo.";
            if(data.UseStore&&StoreLaunch(g) is {} launcher){
                if(!Ask($"Abrir {g.Title} pela {g.Store} com o perfil {modes[rule.Mode]}?"))return "Cancelado.";
                if(!BoostCandidates().Any(c=>g.Matches(c.Path))){
                    using var launched=Process.Start(launcher);
                }
                requested=g;requestedRule=rule;expires=DateTime.UtcNow.AddMinutes(2);skip=null;
                return "Aguardando a janela de "+g.Title;
            }
            var path=g.FileOnly?g.Path:data.Launchers.GetValueOrDefault(g.Path)??"";
            if(!IsGameExe(path,g)){
                var picker=new Microsoft.Win32.OpenFileDialog{InitialDirectory=g.FileOnly?Path.GetDirectoryName(g.Path):g.Path,Title="Selecione o executável do jogo na pasta de instalação",Filter="Jogo|*.exe"};
                if(picker.ShowDialog()!=true)return "Cancelado.";
                path=picker.FileName;
                if(!IsGameExe(path,g))return "Escolha um executável da pasta cadastrada.";
            }
            if(!Ask($"Abrir {path} com o perfil {modes[rule.Mode]}?\nA sessão será restaurada ao fechar o jogo."))return "Cancelado.";
            if(!g.FileOnly){data.Launchers[g.Path]=path;SaveData();}
            if(!BoostCandidates().Any(c=>c.Path.Equals(path,StringComparison.OrdinalIgnoreCase))){
                using var proc=Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=false});
            }
            requested=g;requestedRule=rule;expires=DateTime.UtcNow.AddMinutes(2);skip=null;
            return "Aguardando a janela de "+g.Title;
        }
        void PlayFromCard(GameEntry game){
            if(busy)return;
            busy=true;
            try{output.Text=Play(game);}
            catch(Exception ex){LogFailure("Jogar com Boost",ex);output.Text=Explain(ex);}
            finally{busy=false;}
        }
        Local(playBar,"Jogar com Boost",()=>Play(Pick<GameEntry>(gameList)));
        Local(playBar,"Favoritar ou desfazer",()=>{
            var g=Pick<GameEntry>(gameList);
            if(!data.Favorites.Remove(g.Path))data.Favorites.Add(g.Path);
            SaveData();UpdateLibrary(g.Path);return "Favoritos atualizados.";
        });
        Local(playBar,"Escolher capa",()=>{
            var g=Pick<GameEntry>(gameList);
            if(!ChooseCover(g))return "Cancelado.";
            Inspect();Shelf(shelf,gameList,(Expander)games.Parent,PlayFromCard);return "Capa atualizada.";
        });
        Local(playBar,"Cancelar espera",()=>{requested=null;return "Espera cancelada. O jogo permanece aberto.";});
        toggleBar=()=>OpenOverlay(false);
        void OpenOverlay(bool pinsOnly){
            try{
                if(gameBar is {Editing:true}){gameBar.Collapse();return;}
                var front=GetForegroundWindow();
                GetWindowThreadProcessId(front,out uint pid);
                gameBar?.Close();
                ShowHud(false);
                BoostCandidate? foreground=null;
                if(!active&&!GameBoost.Pending){
                    var candidates=BoostCandidates();
                    Load(candidates);
                    foreground=candidates.FirstOrDefault(c=>c.App.Pid==pid&&c.Game);
                    if(foreground!=null)target.SelectedItem=foreground;
                }
                var current=foreground??target.SelectedItem as BoostCandidate;
                string layout=(active?gamePath:null)??(current==null?null:library.FirstOrDefault(g=>g.Matches(current.Path))?.Path??current.Path)??"default";
                gameBar=new GameOverlay(this,data,SaveData,layout,front,profile,target,
                    ()=>GameBoost.Pending?Restore():Begin(all.FirstOrDefault(c=>c.App==Target()),Rule(),all,false),
                    ()=>authorize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),
                    ()=>(active?session:GameBoost.Pending?"Restauração pendente":"Selecione o perfil e o jogo",GameBoost.Pending,authorize.Visibility==Visibility.Visible));
                gameBar.Show(pinsOnly);nextRead=DateTime.MinValue;
            }catch(Exception ex){gameBar?.Close();output.Text="Overlay indisponível. "+ex.Message;LogFailure("Overlay",ex);}
        }
        Local(actions,"Ativar",()=>Begin(all.FirstOrDefault(c=>c.App==Target()),Rule(),all,false));
        ((Button)actions.Children[0]).Style=(Style)FindResource("Primary");
        Local(actions,"Restaurar sessão",Restore);
        var activate=(Button)actions.Children[0];
        activate.MinWidth=158;activate.MinHeight=48;activate.FontSize=16;
        activate.Content="Ativar boost";
        Status();
        Loaded+=async (_,_)=>{
            try{
                if(GameBoost.RecoverAbandoned()){output.Text="A sessão interrompida foi restaurada.";Status();}
                foreach(var log in data.History.Where(h=>h.Exit is {Checked:false}).TakeLast(3))_=CheckExit(log);
                if(data.Autopilot||data.Rules.Values.Any(r=>r.Auto))await LoadLibrary();
            }catch(Exception ex){output.Text="Verifique a restauração da sessão. "+ex.Message;}
        };
        timer.Tick+=async (_,_)=>{
            gameBar?.Tick();
            if(active && !GameBoost.Pending){
                ownsBoost=active=waitingGame=false;playing=watching=null;generation++;Finish();ShowHud(false);Status();
            }
            if(playing!=null){
                try{
                    if(!GameBoost.Running(playing)){
                        if(watching!=null)output.Text=Restore();
                        else{Finish();playing=null;session=usedMode+" · partida encerrada";Status();}
                    }
                }catch(Exception ex){watching=playing=null;output.Text="Restaure manualmente. "+ex.Message;}
            }
            var now=DateTime.UtcNow;
            if(!active&&data.Autopilot&&requested==null&&pilotState.Text.StartsWith("Alteração"))SyncPilot();
            if(requested!=null&&(now>=expires||active)){requested=null;if(!active)output.Text="Janela não detectada em dois minutos. Selecione o jogo manualmente.";}
            if(IsVisible&&WindowState!=WindowState.Minimized&&page.IsVisible&&!active&&!busy&&now>=refreshStores&&!gameList.IsDropDownOpen){
                refreshStores=now.AddMinutes(2);
                try{var updated=await Task.Run(GameData.Discover);if(!stores.SequenceEqual(updated)){stores=updated;UpdateLibrary((gameList.SelectedItem as GameEntry)?.Path);}}
                catch(Exception ex){output.Text=ex.Message;}
                return;
            }
            bool shouldScan=!active&&!GameBoost.Pending && (requested!=null||data.Autopilot||data.Rules.Values.Any(r=>r.Auto) ||
                IsVisible && WindowState!=WindowState.Minimized && page.IsVisible && (first||now>=nextList));
            if((waitingGame||shouldScan)&&!detecting&&!busy&&now>=nextDetection){
                detecting=true;
                int request=generation;
                try{
                    var items=await Task.Run(BoostCandidates);
                    if(request!=generation||stop.IsCancellationRequested||busy)return;
                    if(!gameList.IsDropDownOpen){
                        int before=detected.Count;
                        foreach(var c in items.Where(c=>c.Game&&!string.IsNullOrWhiteSpace(c.Path))){
                            if(library.Any(g=>g.Matches(c.Path))||detected.Any(g=>g.Matches(c.Path)))continue;
                            detected.Add(new GameEntry(c.App.Name,"Detectado",c.Path,true));
                            Notify($"{c.App.Name} | Possível jogo detectado. Escolha um perfil no Game Booster.");
                        }
                        if(before!=detected.Count)UpdateLibrary((gameList.SelectedItem as GameEntry)?.Path);
                    }
                    if(waitingGame){
                        var found=items.FirstOrDefault(x=>x.Game&&!existing.Contains(x.App));
                        if(found!=null){
                            waitingGame=false;
                            GameBoost.AttachGame(found.App);Record(found);Status();
                        }
                    }else if(!GameBoost.Pending){
                        if(gameBar is not {Editing:true}&&page.IsVisible&&!target.IsDropDownOpen&&(first||now>=nextList)){
                            Load(items);first=false;nextList=now.AddSeconds(data.LightMonitoring?20:10);
                        }
                        if(skip!=null&&!items.Any(c=>c.App==skip)&&!GameBoost.Running(skip))skip=null;
                        if(requested!=null){
                            string exe=requested.FileOnly?requested.Path:data.Launchers.GetValueOrDefault(requested.Path)??"";
                            var match=items.FirstOrDefault(x=>x.Path.Equals(exe,StringComparison.OrdinalIgnoreCase))??
                                items.FirstOrDefault(x=>requested.Matches(x.Path)&&!x.App.Name.Contains("launcher",StringComparison.OrdinalIgnoreCase)&&
                                    !x.App.Name.Contains("crashreport",StringComparison.OrdinalIgnoreCase));
                            if(match!=null){requested=null;skip=match.App;output.Text=Begin(match,requestedRule!,items,true);}
                            return;
                        }
                        foreach(var item in items.Where(x=>x.Game&&x.App!=skip)){
                            var entry=library.FirstOrDefault(g=>g.Matches(item.Path));
                            if(entry==null)continue;
                            var rule=data.Rules.GetValueOrDefault(entry.Path);
                            if(rule?.Auto!=true){
                                if(!data.Autopilot||entry.Store=="Detectado")continue;
                                var check=await Task.Run(()=>new Sensors().Read());
                                if(request!=generation||busy||stop.IsCancellationRequested||!data.Autopilot||GameBoost.Pending)return;
                                var pick=Autopilot.Choose(data.History,entry,modes,data.Targets.GetValueOrDefault(entry.Path,60),
                                    System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Offline,
                                    check.CpuTemp>=90||check.GpuTemp>=85||check.Thermal==true,MemoryInfo.Read()?.Low==true);
                                pilotState.Text=modes[pick.Mode]+" · "+pick.Reason;
                                rule=new(pick.Mode,true,false,false,true,rule?.Overlay==true);
                            }
                            skip=item.App;
                            output.Text=Begin(item,rule,items,true);break;
                        }
                    }
                }catch(Exception ex){output.Text="Detecção · "+ex.Message;if(active)session="Confira o jogo ou restaure a sessão.";Status();}
                finally{detecting=false;nextDetection=DateTime.UtcNow.AddSeconds(3);}
            }
            if(reading||now<nextRead||(!active&&(!page.IsVisible||WindowState==WindowState.Minimized)&&hud==null&&gameBar==null))return;
            reading=true;
            int version=generation;
            try{
                var recording=recorder;
                if(frames!=null && playing!=null)frames.TryStandardCapture(playing);
                bool light=data.LightMonitoring&&!manageHeat;
                var currentGame=playing;
                var (basic,detail,heavy)=await Task.Run(()=>{
                    var report=sensors.Read(light);
                    return (meter.Read(report.GpuLoad),report,currentGame==null||data.LightMonitoring?null:recording?.Background(currentGame.Pid));
                });
                if(stop.IsCancellationRequested||version!=generation)return;
                int.TryParse(basic.Cpu.TrimEnd('%'),out cpuUsage);
                bool visible=IsVisible&&WindowState!=WindowState.Minimized&&page.IsVisible;
                if(visible){cpu(basic.Cpu,cpuUsage);gpu(basic.Gpu,null);ram(basic.Ram,detail.Usage);}
                traffic=detail.Net;
                var usage=new List<string>();
                if(basic.Cpu.Length>0)usage.Add("CPU "+basic.Cpu);
                if(basic.Gpu.Length>0)usage.Add("GPU "+basic.Gpu);
                var thermal=new List<string>();
                if(detail.CpuTemp.HasValue)thermal.Add($"CPU {detail.CpuTemp:F0} °C");
                if(detail.GpuTemp.HasValue)thermal.Add($"GPU {detail.GpuTemp:F0} °C");
                string temperatures=string.Join("    ",thermal);
                var extra=new List<string>(thermal);
                if(detail.CpuMHz.HasValue)extra.Add($"CPU {detail.CpuMHz:F0} MHz");
                if(detail.GpuMHz.HasValue)extra.Add($"GPU {detail.GpuMHz:F0} MHz");
                if(detail.Power.HasValue)extra.Add($"{detail.Power:F0} W");
                if(detail.Vram.HasValue)extra.Add($"VRAM {detail.Vram:F0}"+(detail.Capacity.HasValue?$"/{detail.Capacity:F0}":"")+" MiB");
                if(heavy!=null)extra.Add("Segundo plano · "+heavy);
                if(detail.PowerCap==true)extra.Add("Limite de potência");
                if(playing!=null && GameWindowMode(playing.Pid) is {Length:>0} windowMode)extra.Add(windowMode);
                if(networkLive.Length>0)traffic+="    "+networkLive;
                sensorText.Text=string.Join("    ",extra)+"\n"+traffic;
                advice.Text=Sensors.Advice(detail,basic.Cpu,basic.Gpu);
                var memory=MemoryInfo.Read();
                memoryText.Text=memory?.ToString()??"";
                memoryText.Foreground=memory?.Low==true?Brushes.Orange:muted;
                bool pressureWarning=memory?.Low==true;
                if(pressureWarning)advice.Text+=" Pouca margem de memória. Salve o trabalho e revise os processos antes de abrir outro jogo.";
                bool hot=detail.GpuTemp>=85||detail.CpuTemp>=90||detail.Thermal==true;
                if(frames!=null){
                    if(recorder?.Sample(basic,detail,frames.Stats,heavy) is string notice)output.Text=notice;
                    if(detail.Thermal.HasValue)limited=limited==true||detail.Thermal.Value;
                    if(playing!=null){
                        try{
                            using var proc=Process.GetProcessById(playing.Pid);
                            trend.Enqueue(proc.PrivateMemorySize64);
                            if(trend.Count>30)trend.Dequeue();
                            if(trend.Count==30 && trend.Last()-trend.First()>536870912 && trend.Zip(trend.Skip(1),(a,b)=>b>a).Count(b=>b)>=23)
                                {pressureWarning=true;advice.Text+=" A memória privada do jogo cresceu mais de 512 MiB em 30 amostras. Confira se o crescimento continua.";}
                        }catch(Exception){}
                    }
                    bool gpuBusy=int.TryParse(basic.Gpu.TrimEnd('%'),out int gpuLoad)&&gpuLoad>=95;
                    bool videoPressure=detail.Capacity>0&&detail.Vram>=detail.Capacity*.92;
                    if(dynamicApps.Length>0 && int.TryParse(basic.Cpu.TrimEnd('%'),out int loadPercent) &&
                        adaptive.Update(loadPercent>=85||detail.Usage>=85||memory?.Low==true||gpuBusy||videoPressure,
                            loadPercent<65&&detail.Usage<80&&!gpuBusy&&!videoPressure&&memory?.Low!=true)){
                        try{
                            GameBoost.AdjustBackground(dynamicApps,adaptive.Busy);
                            if(adaptive.Busy)affected=affected.Union(dynamicApps.Where(GameBoost.Running).Select(x=>x.Name)).ToArray();
                            session=usedMode+" · "+title+(adaptive.Busy?" · prioridade reduzida em segundo plano":" · carga normal");
                            Status();
                        }catch(Exception ex){dynamicApps=[];output.Text="Ajuste adaptativo pausado · "+ex.Message;}
                    }
                    if(frames.Stats.Recent().Count(t=>t>50)>=3){pressureWarning=true;advice.Text+=" Vários quadros acima de 50 ms. Teste um limite de FPS mais baixo.";}
                }
                advice.Foreground=hot?Brushes.Orange:muted;
                if(hot && data.Hud.Alerts && active && tray?.Visible==true && now>=nextAlert){
                    tray.ShowBalloonTip(5000,"Temperatura elevada",temperatures,System.Windows.Forms.ToolTipIcon.Warning);
                    nextAlert=now.AddMinutes(3);
                }
                live.Text=detail.CpuTemp==null?"CPU sem sensor de temperatura · requer Libre Hardware Monitor ou Open Hardware Monitor com WMI.":"";
                if(frames!=null){
                    static double? Max(double? a,double? b)=>a==null?b:b==null?a:Math.Max(a.Value,b.Value);
                    cpuPeak=Max(cpuPeak,detail.CpuTemp);gpuPeak=Max(gpuPeak,detail.GpuTemp);
                    ramPeak=Max(ramPeak,detail.Ram);vramPeak=Max(vramPeak,detail.Vram);
                    if(int.TryParse(basic.Cpu.TrimEnd('%') ,out var c)){cpuSum+=c;cpuSamples++;}
                    if(int.TryParse(basic.Gpu.TrimEnd('%') ,out var g)){gpuSum+=g;gpuSamples++;}
                    UpdateCapture();
                }
                warningActive=hot||pressureWarning;
                string load=string.Join("    ",usage);
                quick.Text=string.Join("    |    ",new[]{frames?.Summary(true),temperatures}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                brief=string.Join("    ",new[]{load,basic.Ram.Length>0?"RAM "+basic.Ram:null,frames?.Summary(true),temperatures}.Where(x=>!string.IsNullOrEmpty(x)));
                full=load+"    RAM "+basic.Ram+"\n"+sensorText.Text+(frames==null?"":"\n"+frameText.Text);
                hudLines=[frames==null?"Aguardando partida":frames.Summary(true) is {Length:>0} summary?summary:"FPS indisponível",brief,full];
                hudWarning=warningActive?advice.Text:"";
                var targetFps=data.Targets.GetValueOrDefault(gamePath??"",60);
                var statsNow=frames?.Stats.Read();
                bool drop=frames?.Summary(true).Length>0 && statsNow?.Last>1000d/(targetFps*.65);
                if(data.FpsAlerts&&drop){
                    hudWarning=hot?"Temperatura elevada | Queda de FPS":"Queda de FPS";
                    if(now>=nextFpsAlert){Notify($"{title} | Queda de FPS em relação à meta de {targetFps}.");nextFpsAlert=now.AddSeconds(40);}
                }
                if(hot&&data.Hud.Alerts&&now>=nextHeatNotice){Notify("Temperatura elevada | "+temperatures);nextHeatNotice=now.AddMinutes(2);}
                if(hot&&data.Hud.Alerts)hudWarning="Temperatura elevada"+(drop&&data.FpsAlerts?" | Queda de FPS":"");
                if(active&&data.Hud.Alerts&&detail.Capacity>0&&detail.Vram>=detail.Capacity*.92){
                    var alert=$"VRAM {100*detail.Vram/detail.Capacity:F0}%";
                    if(!hudWarning.Contains("VRAM"))hudWarning=hudWarning.Length>0?hudWarning+" | "+alert:alert;
                    if(now>=vramNotice){Notify(alert+" | Considere reduzir texturas.");vramNotice=now.AddMinutes(3);}
                }
                string ping=networkLive.Split('·')[0].Trim();
                if(!ping.StartsWith("Ping "))ping="Ping N/D";
                Collect(basic,detail,frames?.Summary(true),statsNow?.Low,temperatures,ping);
                hudCompact=string.Join(" | ",new[]{frames?.Summary(true) is {Length:>0} fps?fps:"FPS N/D",
                    statsNow?.Low is double low?$"1% low {low:F0}":"1% low N/D",temperatures.Length>0?temperatures:"Temp. N/D",ping});
                gameBar?.Alert(hudWarning);
                gameBar?.Read(basic,detail,frames);
                hudTimes=hud!=null&&!MinimalSession&&data.Hud is {Mode:2,Chart:true}&&SessionMetrics.HasFlag(HudMetric.Fps)?frames?.Stats.Recent()??[]:[];
                if(visible)DisplayReadings();else if(hud!=null)RenderHud();
            }catch(Exception ex){live.Visibility=Visibility.Visible;live.Text="Leitura indisponível · "+ex.Message;}
            finally{reading=false;nextRead=DateTime.UtcNow.AddSeconds(data.LightMonitoring&&!manageHeat?5:2);}
        };
    }
}
