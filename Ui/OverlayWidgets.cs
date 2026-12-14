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
        readonly Polyline graph=new(){Stroke=green,StrokeThickness=1.7,Width=267,Height=44};
        readonly Viewbox chartBox=new(){Stretch=Stretch.Fill,Height=44,Visibility=Visibility.Collapsed};
        readonly List<(TextBlock Label,ProgressBar Bar)> gauges=[];
        readonly TextBlock network=Text("",13),appList=Text("",13);
        Action update=()=>{};
        Action? loadAudio;
        long nextApps,nextAudio;
        bool fetching;
        static Button ActionButton(Panel p,string label,Action callback){
            var button=Add(p,new Button{Content=label,Padding=new Thickness(10,7,10,7)});
            button.Click+=(_,_)=>callback();return button;
        }
        void Performance(){
            var w=Card("Desempenho","\uE9D9",316);
            var p=w.Body;
            p.Children.Add(fps);fps.FontWeight=FontWeights.SemiBold;fps.Foreground=green;fps.FontSize=21;
            p.Children.Add(percent);
            graph.Margin=new Thickness(0,5,0,5);graph.HorizontalAlignment=HorizontalAlignment.Left;
            chartBox.Child=graph;p.Children.Add(chartBox);
            foreach(string name in new[]{"CPU","GPU","RAM","VRAM"}){
                var row=new DockPanel{Margin=new Thickness(0,0,0,3)};
                var label=Text("Medindo",12,dim);DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);
                row.Children.Add(Text(name,12));p.Children.Add(row);
                var bar=new ProgressBar{Height=4,Foreground=name switch{"CPU"=>Brushes.LightSkyBlue,"GPU"=>green,"RAM"=>Brushes.Plum,_=>accent},
                    Background=line,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,0,8)};
                gauges.Add((label,bar));p.Children.Add(bar);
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
            var summary=frames?.Summary(true);
            fps.Text=frames==null?"Sem partida ativa":string.IsNullOrEmpty(summary)?"FPS indisponível":summary;
            var stats=frames?.Stats.Read();
            percent.Text=stats?.Last!=null?$"{stats.Value.Last:F1} ms por quadro"+(stats.Value.Low!=null?$"    1% low {stats.Value.Low:F0} FPS":""):"FPS disponível durante a partida";
            var values=frames?.Stats.Recent()??[];
            graph.Points=new PointCollection(values.Select((v,i)=>new Point(i*265d/Math.Max(1,values.Length-1),43-Math.Min(50,v)*.84)));
            graph.Visibility=values.Length>=2&&data.Hud.Chart?Visibility.Visible:Visibility.Collapsed;
            chartBox.Visibility=graph.Visibility;
            if(graph.Visibility!=Visibility.Visible)percent.Margin=new Thickness(0,4,0,14);else percent.Margin=new Thickness(0);
            var perf=widgets["Desempenho"].Mini;
            perf.Text=string.Join("   ·   ",new[]{summary,sample.Cpu.Length>0?"CPU "+sample.Cpu:null,
                sample.Gpu.Length>0?"GPU "+sample.Gpu:null,sensors.GpuTemp.HasValue?$"{sensors.GpuTemp:F0} °C":null}.Where(x=>!string.IsNullOrEmpty(x)));
            if(perf.Text.Length==0)perf.Text="RAM "+sample.Ram;
            perf.Foreground=main.hudWarning==""?light:Brushes.Salmon;
            network.Text=sensors.Net;
            widgets["Rede"].Mini.Text=string.IsNullOrWhiteSpace(main.networkLive)?sensors.Net:main.networkLive;
        }
        void Booster(ComboBox profile,ComboBox target,Func<string> change,Action authorize,Func<(string status,bool locked,bool canAuthorize)> state){
            var w=Card("Game Booster","\uE7FC",247);
            var p=w.Body;
            var label=Text("",13);p.Children.Add(label);
            var modes=Add(p,new ComboBox{ItemsSource=profile.ItemsSource,SelectedIndex=profile.SelectedIndex,ToolTip="Perfil da sessão"});
            modes.SelectionChanged+=(_,_)=>{if(modes.SelectedIndex>=0)profile.SelectedIndex=modes.SelectedIndex;};
            var games=Add(p,new ComboBox{ItemsSource=target.ItemsSource,SelectedItem=target.SelectedItem,ToolTip="Janela do jogo"});
            games.DropDownOpened+=(_,_)=>{
                if(games.ItemsSource!=target.ItemsSource){games.ItemsSource=target.ItemsSource;games.SelectedItem=target.SelectedItem;}
            };
            games.SelectionChanged+=(_,_)=>{if(games.SelectedItem!=null)target.SelectedItem=games.SelectedItem;};
            var button=ActionButton(p,"Ativar Game Booster",()=>{
                if(main.busy)return;
                main.busy=true;
                try{feedback.Text=main.output.Text=change();}
                catch(Exception e){feedback.Text=e.Message;}
                finally{main.busy=false;Tick();}
            });
            var enabledColor=ColorBrush("#166146");var idleColor=ColorBrush("#AE233B");
            button.FontWeight=FontWeights.SemiBold;button.Margin=new Thickness(0,9,0,0);
            var capture=ActionButton(p,"Autorizar FPS",authorize);
            update+=()=>{
                var s=state();
                bool active=main.ownsBoost;
                label.Text=s.locked?s.status:games.SelectedItem==null&&profile.SelectedIndex==2?"Detectar jogo ao abrir":"Selecione o perfil e o jogo";label.Foreground=active?green:dim;
                w.Mini.Text=s.status;w.Mini.Foreground=active?green:accent;
                w.Card.BorderBrush=active?green:accent;
                modes.Visibility=games.Visibility=s.locked?Visibility.Collapsed:Visibility.Visible;
                games.IsEnabled=target.IsEnabled;
                if(!target.IsEnabled)games.Visibility=Visibility.Collapsed;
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
            var w=Card("Ajustes","\uE713",264);
            w.PinButton.Visibility=Visibility.Collapsed;
            var p=w.Body;
            var label=Text("",13);p.Children.Add(label);
            var slider=Add(p,new Slider{Minimum=40,Maximum=100,TickFrequency=5,IsSnapToTickEnabled=true,Value=data.Hud.Opacity,IsMoveToPointEnabled=true});
            void Opacity(){
                label.Text=$"Opacidade    {slider.Value:F0}%";
                foreach(var item in widgets.Values)item.Card.Opacity=slider.Value/100;
            }
            Opacity();
            slider.ValueChanged+=(_,_)=>{main.hudOpacity!.Value=slider.Value;Opacity();};
            var chart=Add(p,new CheckBox{Content="Gráfico de tempo por quadro",IsChecked=data.Hud.Chart});
            chart.Click+=(_,_)=>{main.hudChart!.IsChecked=chart.IsChecked;main.updateHud?.Invoke();};
            var compact=Add(p,new CheckBox{Content="Fixar só o resumo",IsChecked=data.CompactPins});
            compact.Click+=(_,_)=>data.CompactPins=compact.IsChecked==true;
            LabelLine(p,"Ctrl + Alt + G    Overlay\nCtrl + Alt + F8    Painel compacto");
        }
        public void Tick(){
            if(ending)return;
            if(Editing)clock.Text=DateTime.Now.ToString("HH:mm");
            update();
            var audio=widgets["Áudio"];
            if(audio.Open&&(Editing||audio.Pin)&&Environment.TickCount64>=nextAudio){
                if((Editing||!data.CompactPins)&&!audio.Card.IsMouseOver&&!audio.Card.IsKeyboardFocusWithin)loadAudio?.Invoke();
                nextAudio=Environment.TickCount64+2500;
                mixer.Refresh();
            }
            var bg=widgets["Segundo plano"];
            if(bg.Open&&(Editing||bg.Pin)&&!fetching&&Environment.TickCount64>=nextApps){
                nextApps=Environment.TickCount64+6000;
                _=RefreshApps(bg);
            }
        }
    }
    Slider? hudOpacity;
    CheckBox? hudChart;
    Action? updateHud;
    int sessionPid;
}
