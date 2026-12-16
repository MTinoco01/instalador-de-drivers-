using Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Ui;
public partial class MainWindow
{
    sealed partial class GameOverlay
    {
        readonly TextBlock fps=Text("Aguardando dados",18),percent=Text("",12,dim);
        readonly StackPanel meters=new();
        readonly TextBlock summaryText=Text("Coletando dados",13,dim);
        string cpuInfo="Medindo",gpuInfo="Medindo";
        string shortStats="Coletando dados",frameInfo="",normalSummary="Coletando dados";
        readonly Polyline graph=new(){Stroke=green,StrokeThickness=1.7,Width=267,Height=44};
        readonly Viewbox chartBox=new(){Stretch=Stretch.Fill,Height=44,Visibility=Visibility.Collapsed};
        readonly List<(TextBlock Label,ProgressBar Bar)> gauges=[];
        readonly TextBlock network=Text("",13),appList=Text("",13);
        Action update=()=>{},syncOptions=()=>{};
        Action? loadAudio;
        long nextApps,nextAudio;
        bool fetching;
        static Button ActionButton(Panel p,string label,Action callback){
            var button=Add(p,new Button{Content=label,Padding=new Thickness(10,7,10,7)});
            button.Click+=(_,_)=>callback();return button;
        }
        void Performance(){
            var w=Card("Desempenho","\uE9D9",290);
            var p=w.Body;
            p.Children.Add(fps);fps.FontWeight=FontWeights.SemiBold;fps.Foreground=green;fps.FontSize=21;
            p.Children.Add(percent);
            summaryText.Margin=new Thickness(0,6,0,0);summaryText.LineHeight=21;
            p.Children.Add(summaryText);
            graph.Margin=new Thickness(0,5,0,5);graph.HorizontalAlignment=HorizontalAlignment.Left;
            chartBox.Child=graph;p.Children.Add(chartBox);p.Children.Add(meters);
            foreach(string name in new[]{"CPU","GPU","RAM","VRAM"}){
                var row=new DockPanel{Margin=new Thickness(0,0,0,3)};
                var label=Text("Medindo",12,dim);DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);
                row.Children.Add(Text(name,12));meters.Children.Add(row);
                var bar=new ProgressBar{Height=4,Foreground=name switch{"CPU"=>Brushes.LightSkyBlue,"GPU"=>green,"RAM"=>Brushes.Plum,_=>accent},
                    Background=line,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,0,8)};
                gauges.Add((label,bar));meters.Children.Add(bar);
            }
            w.Mini.Text="Medindo desempenho";
        }
        public void Read(BoostMeter.Sample sample,Sensors.Report sensors,Frames? frames){
            static int? Parse(string value)=>int.TryParse(value.TrimEnd('%'),out var n)?n:null;
            void Meter(int i,double? n,string? note){
                var (label,bar)=gauges[i];
                bar.Value=n.HasValue?Math.Clamp(n.Value,0,100):0;
                label.Text=string.Join("   ",new[]{n.HasValue?$"{n:F0}%":null,note}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                if(label.Text.Length==0)label.Text="Indisponível";
            }
            Meter(0,Parse(sample.Cpu),sensors.CpuTemp.HasValue?$"{sensors.CpuTemp:F0} °C":null);
            Meter(1,Parse(sample.Gpu),sensors.GpuTemp.HasValue?$"{sensors.GpuTemp:F0} °C":null);
            Meter(2,sensors.Usage,sample.Ram);
            Meter(3,sensors.Capacity>0?sensors.Vram*100/sensors.Capacity:null,sensors.Vram.HasValue?$"{sensors.Vram:F0} MiB":null);
            cpuInfo=gauges[0].Label.Text;gpuInfo=gauges[1].Label.Text;
            var summary=frames?.Summary(true);
            fps.Text=frames==null?"Sem partida ativa":string.IsNullOrEmpty(summary)?"FPS indisponível":summary;
            var stats=frames?.Stats.Read();
            frameInfo=stats?.Last!=null?$"{stats.Value.Last:F1} ms por quadro"+(stats.Value.Low!=null?$"    1% low {stats.Value.Low:F0} FPS":""):frames==null?"":"Aguardando captura de quadros";
            var values=frames!=null&&data.Hud.Mode==2&&data.Hud.Chart&&Mask.HasFlag(HudMetric.Fps)&&
                widgets["Desempenho"] is {Open:true} card&&card.Details.Visibility==Visibility.Visible?frames.Stats.Recent():[];
            if(values.Length>1){
                double peak=values.Max();
                graph.Stroke=peak>50?Brushes.Salmon:green;
                chartBox.ToolTip=$"Tempo por quadro | Média {values.Average():F1} ms | Pico {peak:F1} ms";
                frameInfo+=$" | Pico {peak:F1} ms";
            }
            graph.Points=new PointCollection(values.Select((v,i)=>new Point(i*265d/Math.Max(1,values.Length-1),43-Math.Min(50,v)*.84)));
            string vram=sensors.Capacity>0&&sensors.Vram.HasValue?$"{gauges[3].Bar.Value:F0}%":"N/D";
            normalSummary=$"CPU {gauges[0].Label.Text}   |   GPU {gauges[1].Label.Text}\nRAM {sample.Ram}   |   VRAM {vram}";
            shortStats=string.Join("  |  ",new[]{summary,sample.Cpu.Length>0?"CPU "+sample.Cpu:null,
                sample.Gpu.Length>0?"GPU "+sample.Gpu:null,sensors.GpuTemp.HasValue?$"{sensors.GpuTemp:F0} °C":null}.Where(x=>!string.IsNullOrEmpty(x)));
            if(shortStats.Length==0)shortStats="RAM "+sample.Ram;
            PerformanceText();
            network.Text=sensors.Net;
            widgets["Rede"].Mini.Text=string.IsNullOrWhiteSpace(main.networkLive)?sensors.Net:main.networkLive;
        }
        HudMetric Mask=>data.GameMetrics.GetValueOrDefault(key,data.Metrics);
        void PerformanceText(){
            bool custom=data.GameMetrics.ContainsKey(key);
            bool detailed=data.Hud.Mode==2;
            bool warning=main.hudWarning.Length!=0;
            var ink=data.Hud.Color switch{1=>Brushes.LightGreen,2=>Brushes.SkyBlue,3=>Appearance.Accent,_=>light};
            fps.FontSize=18+Math.Clamp(data.Hud.Size,0,2)*3;
            fps.Foreground=warning?Brushes.Salmon:ink;
            bool useFps=(!custom&&data.Hud.Mode==0)||Mask.HasFlag(HudMetric.Fps);
            bool filtered=custom||data.CustomMetrics;
            fps.Visibility=useFps?Visibility.Visible:Visibility.Collapsed;
            for(int i=0;i<4;i++){
                bool show=Mask.HasFlag((HudMetric)(4<<i));
                meters.Children[i*2].Visibility=gauges[i].Bar.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                if(i<2)gauges[i].Label.Text=filtered?
                    main.readings.GetValueOrDefault(i==0?HudMetric.Cpu:HudMetric.Gpu,"N/D").Split(' ').Last():
                    i==0?cpuInfo:gpuInfo;
            }
            summaryText.Text=filtered?main.Values(Mask&~HudMetric.Fps):normalSummary;
            percent.Text=warning?main.hudWarning:filtered?main.Values(Mask&(HudMetric.Low|HudMetric.Temperature|HudMetric.Ping)):frameInfo;
            percent.Foreground=warning?Brushes.Salmon:dim;
            percent.Visibility=warning||detailed&&percent.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            summaryText.Visibility=(data.Hud.Mode==1||custom&&!detailed)&&summaryText.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            meters.Visibility=detailed?Visibility.Visible:Visibility.Collapsed;
            chartBox.Visibility=detailed&&useFps&&data.Hud.Chart&&graph.Points.Count>=2?Visibility.Visible:Visibility.Collapsed;
            meters.Margin=new Thickness(0,chartBox.Visibility==Visibility.Visible?0:10,0,0);
            var mini=widgets["Desempenho"].Mini;
            mini.Text=data.CompactStats?(main.hudCompact.Length>0?main.hudCompact:"FPS N/D | 1% low N/D | Temp. N/D | Ping N/D"):
                data.Hud.Mode==0?fps.Text:shortStats;
            if(custom||filtered&&data.Hud.Mode!=0)mini.Text=main.Values(Mask);
            if(main.MinimalSession&&!Editing&&!custom&&!filtered)mini.Text=fps.Text;
            if(warning)mini.Text+=" | "+main.hudWarning;
            mini.Foreground=warning?Brushes.Salmon:ink;
        }
        public void ApplyPresentation(){
            if(ending)return;
            syncOptions();PerformanceText();
            foreach(var w in widgets.Values){
                Present(w);
                if(w.Id is not ("Desempenho" or "Game Booster"))
                    w.Mini.Foreground=data.Hud.Color switch{1=>Brushes.LightGreen,2=>Brushes.SkyBlue,3=>Appearance.Accent,_=>light};
                if(w.Floating is not Window floating)continue;
                if((floating.Content==w.Card)==Compact(w)){
                    floating.Content=null;
                    if(w.Mini.Parent is Border old)old.Child=null;
                    floating.Content=PinContent(w);
                }
                if(floating.Content is Border content){
                    content.Opacity=w.Card.Opacity;
                    content.Background=Backdrop(data.OverlaySurface);
                    content.BorderThickness=new Thickness(data.HideChrome||data.OverlaySurface==2?0:1);
                    w.Mini.Effect=Shadow(data.OverlaySurface);
                    w.Body.Effect=Shadow(data.OverlaySurface);
                    if(content!=w.Card)content.MaxWidth=Single(w)?area.Width*.96/scale:w.Card.Width;
                }
            }
        }
        void Booster(ComboBox profile,ComboBox target,Func<string> change,Action authorize,Func<(string status,bool locked,bool canAuthorize)> state){
            var w=Card("Game Booster","\uE7FC",222);
            var p=w.Body;
            var label=Text("",13);p.Children.Add(label);
            var modes=Add(p,new ComboBox{ItemsSource=profile.ItemsSource,SelectedIndex=profile.SelectedIndex,ToolTip="Perfil da sessão"});
            modes.SelectionChanged+=(_,_)=>{if(modes.SelectedIndex>=0)profile.SelectedIndex=modes.SelectedIndex;};
            var picker=new Grid();p.Children.Add(picker);
            var games=Add(picker,new ComboBox{ItemsSource=target.ItemsSource,SelectedItem=target.SelectedItem,ToolTip="Janela do jogo"});
            var placeholder=Text("",13,dim);placeholder.Margin=new Thickness(14,0,36,0);
            placeholder.IsHitTestVisible=false;picker.Children.Add(placeholder);
            games.DropDownOpened+=(_,_)=>{
                if(games.ItemsSource!=target.ItemsSource){games.ItemsSource=target.ItemsSource;games.SelectedItem=target.SelectedItem;}
            };
            games.SelectionChanged+=(_,_)=>{if(games.SelectedItem!=null)target.SelectedItem=games.SelectedItem;};
            var button=ActionButton(p,"Ativar",()=>{
                if(main.busy)return;
                main.busy=true;
                try{feedback.Text=main.output.Text=change();}
                catch(Exception e){feedback.Text=e.Message;}
                finally{main.busy=false;Tick();}
            });
            var enabledColor=ColorBrush("#166146");var idleColor=Appearance.Primary;
            button.FontWeight=FontWeights.SemiBold;button.Margin=new Thickness(0,9,0,0);
            var capture=ActionButton(p,"Autorizar FPS",authorize);
            update+=()=>{
                var s=state();
                bool active=main.ownsBoost;
                label.Text=s.locked?s.status:profile.SelectedIndex==2?"Maior desempenho e consumo de energia":"Perfil e jogo";
                label.Foreground=active?green:dim;
                placeholder.Text=profile.SelectedIndex==2?"Detectar ao abrir":"Selecione um jogo";
                placeholder.Visibility=games.SelectedItem==null?Visibility.Visible:Visibility.Collapsed;
                w.Mini.Text=s.status;w.Mini.Foreground=active?green:accent;
                w.Card.BorderBrush=active?green:accent;
                modes.Visibility=s.locked?Visibility.Collapsed:Visibility.Visible;
                games.IsEnabled=target.IsEnabled;
                picker.Visibility=target.IsEnabled&&!s.locked?Visibility.Visible:Visibility.Collapsed;
                capture.Visibility=s.canAuthorize?Visibility.Visible:Visibility.Collapsed;
                button.Content=s.locked?"Restaurar sessão":"Ativar";
                button.Background=active?enabledColor:idleColor;
            };
        }
        void Audio(){
            var w=Card("Áudio","\uE767",276);
            var rows=new StackPanel();
            void Load()=>mixer.Load(rows,s=>w.Mini.Text=s);
            loadAudio=Load;
            w.Body.Children.Add(rows);
        }
        void Network(){
            var w=Card("Rede","\uE968",206);
            var p=w.Body;
            p.Children.Add(network);
            var lineText=Text("",12,dim);p.Children.Add(lineText);
            var row=Bar(p);
            var host=Add(row,new TextBox{Text=main.pingHost!.Text,Width=134,Padding=new Thickness(5),ToolTip="IP ou nome do servidor"});
            var button=ActionButton(row,"Medir ping",()=>{
                if(main.pingStop!.IsEnabled)main.pingStop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if(main.pingStart!.IsEnabled){
                    main.pingHost.Text=host.Text;
                    main.pingStart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                Tick();
            });
            var continuous=Add(p,new CheckBox{Content="Monitorar continuamente",IsChecked=main.pingContinuous!.IsChecked});
            continuous.Click+=(_,_)=>main.pingContinuous.IsChecked=continuous.IsChecked;
            update+=()=>{
                bool running=main.pingStop!.IsEnabled;
                host.IsEnabled=continuous.IsEnabled=!running;
                button.Content=running?"Parar":"Medir ping";
                lineText.Text=main.pingReport!.Text;
            };
            w.Mini.Text="Medindo tráfego";
        }
        void BackgroundApps(){
            var w=Card("Segundo plano","\uECAA",260);
            w.Body.Children.Add(Text("Maior uso de RAM por aplicativo",12,dim));
            appList.LineHeight=25;w.Body.Children.Add(appList);
            w.Mini.Text="Medindo RAM";
        }
        async Task RefreshApps(Widget w){
            fetching=true;
            try{
                var ranks=await Task.Run(()=>{
                    using var self=Process.GetCurrentProcess();
                    int session=self.SessionId;
                    var totals=new Dictionary<string,long>();
                    foreach(var p in Process.GetProcesses())using(p)try{
                        if(p.Id==self.Id||p.SessionId!=session||p.Id==main.sessionPid)continue;
                        string name=p.ProcessName;
                        totals[name]=totals.GetValueOrDefault(name)+p.WorkingSet64;
                    }catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException){}
                    return totals.OrderByDescending(p=>p.Value).Take(6).Select(p=>$"{p.Key}    {p.Value/1048576d:F0} MiB").ToArray();
                });
                if(ending)return;
                appList.Text=string.Join("\n",ranks);
                w.Mini.Text=ranks.FirstOrDefault()??"Sem dados de RAM";
            }catch(Exception){appList.Text="Leitura indisponível.";}
            finally{fetching=false;}
        }
        void Options(){
            var w=Card("Ajustes","\uE713",335);
            w.PinButton.Visibility=Visibility.Collapsed;
            var p=w.Body;
            var mode=Add(p,new ComboBox{ItemsSource=PerformanceModes,
                SelectedIndex=data.CompactStats?3:Math.Clamp(data.Hud.Mode,0,2),ToolTip="Desempenho"});
            var compact=Add(p,new CheckBox{Content="Resumir painéis fixados",IsChecked=data.CompactPins,
                ToolTip="O resumo aparece agora e continua ao voltar ao jogo."});
            var chart=Add(p,new CheckBox{Content="Gráfico de tempo por quadro",IsChecked=data.Hud.Chart});
            var row=new DockPanel{Margin=new Thickness(0,6,8,0)};
            p.Children.Add(row);
            var label=Text("",13);label.Width=120;row.Children.Add(label);
            var slider=new Slider{Minimum=40,Maximum=100,TickFrequency=5,IsSnapToTickEnabled=true,Value=data.Hud.Opacity,IsMoveToPointEnabled=true};
            row.Children.Add(slider);
            void Sync(){
                label.Text=$"Opacidade  {slider.Value:F0}%";
                chart.IsEnabled=Mask.HasFlag(HudMetric.Fps)&&mode.SelectedIndex==2&&widgets["Desempenho"].Details.Visibility==Visibility.Visible;
                chart.ToolTip=chart.IsEnabled?"Mostrar quando houver quadros":"Disponível na visualização completa";
            }
            update+=Sync;Sync();
            slider.ValueChanged+=(_,_)=>{main.hudOpacity!.Value=slider.Value;Sync();ApplyPresentation();};
            chart.Click+=(_,_)=>{main.hudChart!.IsChecked=chart.IsChecked;main.updateHud?.Invoke();ApplyPresentation();};
            mode.SelectionChanged+=(_,_)=>{
                if(mode.SelectedIndex<0)return;
                var perf=widgets["Desempenho"];
                perf.Open=true;
                if(mode.SelectedIndex!=3&&data.CompactPins&&perf.Pin){
                    compact.IsChecked=false;
                    data.CompactPins=false;
                }
                perf.Expanded=false;
                main.hudMode!.SelectedIndex=mode.SelectedIndex;
                ApplyPresentation();Paint(perf);Sync();
                Panel.SetZIndex(w.Card,++z);
            };
            compact.Click+=(_,_)=>{
                data.CompactPins=compact.IsChecked==true;
                foreach(var item in widgets.Values)item.Expanded=false;
                if(data.CompactPins&&!HasPins){
                    var perf=widgets["Desempenho"];perf.Open=perf.Pin=true;Paint(perf);
                }
                if(data.CompactPins&&data.CompactStats&&widgets.Values.Count(v=>v.Open&&v.Pin)==1&&widgets["Desempenho"].Pin)
                    feedback.Text="O desempenho já está em uma linha. Fixe outro painel para resumi-lo.";
                else feedback.Text=data.CompactPins?"Resumo ativo   |   Use a seta para ver os controles   |   Esc para jogar":
                    "Painéis completos   |   Arraste pelo título   |   Esc para jogar";
                ApplyPresentation();Sync();
            };
            syncOptions=main.DesignControls(p,true);
            p.Children.Add(Text("Esc mantém os painéis fixados.",12,dim));
        }
        public void Tick(){
            if(ending)return;
            if(Editing)clock.Text=DateTime.Now.ToString("HH:mm");
            if(Editing||widgets["Rede"] is {Open:true,Pin:true}||widgets["Game Booster"] is {Open:true,Pin:true})update();
            var audio=widgets["Áudio"];
            if(audio.Open&&(Editing||audio.Pin)&&Environment.TickCount64>=nextAudio){
                if((Editing||!data.CompactPins)&&!audio.Card.IsMouseOver&&!audio.Card.IsKeyboardFocusWithin)loadAudio?.Invoke();
                nextAudio=Environment.TickCount64+(data.LightMonitoring?7000:2500);
                mixer.Refresh();
            }
            var bg=widgets["Segundo plano"];
            if(bg.Open&&(Editing||bg.Pin)&&!fetching&&Environment.TickCount64>=nextApps){
                nextApps=Environment.TickCount64+(data.LightMonitoring?14000:6000);
                _=RefreshApps(bg);
            }
        }
    }
    Slider? hudOpacity;
    CheckBox? hudChart;
    Action? updateHud;
    int sessionPid;
}
