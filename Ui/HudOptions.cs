using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace Ui;
public partial class MainWindow
{
    bool compactFloat;
    string? overlayGamePath;
    bool MinimalSession=>gaming.AutoMinimal&&sessionPid!=0;
    HudMetric SessionMetrics=>gaming.GameMetrics.GetValueOrDefault(overlayGamePath??"",gaming.Metrics);
    HudOptions hudStyle=new();
    string[] hudLines=["","",""];
    string hudWarning="",hudCompact="";
    static readonly string[] PerformanceModes=["Só FPS","Resumo","Completo","Uma linha"];
    ComboBox? hudMode;
    double[] hudTimes=[];
    System.Windows.Shapes.Polyline hudGraph=new();
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr window,int id);
    void ConfigureHud(Panel p,GameData data,Action save)
    {
        var old=data.Hud??new();
        CheckBox Option(string label,bool enabled,Action<bool> change){
            var check=Add(p,new CheckBox{Content=label,IsChecked=enabled});
            check.Click+=(_,_)=>{
                change(check.IsChecked==true);RenderHud();gameBar?.ApplyPresentation();
                try{save();}catch(Exception ex){output.Text=ex.Message;}
            };
            return check;
        }
        Option("Encaixar painéis próximos",data.SnapPanels,v=>data.SnapPanels=v);
        Option("Reduzir opacidade ao voltar ao jogo",data.AutoFade,v=>data.AutoFade=v);
        Option("Avisar sobre quedas de FPS",data.FpsAlerts,v=>data.FpsAlerts=v);
        var bar=Bar(p);
        ComboBox Options(string label,int value,params string[] items)=>Add(bar,new ComboBox{
            ToolTip=label,ItemsSource=items,SelectedIndex=Math.Clamp(value,0,items.Length-1),MinWidth=115});
        var mode=hudMode=Options("Desempenho",data.CompactStats?3:old.Mode,PerformanceModes);
        var corner=Options("Posição",old.Corner,"Topo esquerdo","Topo direito","Base esquerda","Base direita");
        var size=Options("Fonte",old.Size,"Pequena","Normal","Grande");
        var color=Options("Cor",old.Color,"Branco","Verde","Azul","Cor do tema");
        var chart=Add(p,new CheckBox{Content="Gráfico dos últimos 120 quadros (até 50 ms)",IsChecked=old.Chart});
        var alerts=Add(p,new CheckBox{Content="Avisar sobre temperatura elevada na bandeja",IsChecked=old.Alerts});
        syncDesign=DesignControls(p,false);
        var info=Add(p,new TextBlock());
        var opacity=Add(p,new Slider{Minimum=40,Maximum=100,Value=Math.Clamp(old.Opacity,40,100),TickFrequency=5,IsSnapToTickEnabled=true});
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        void Flush(){
            if(!timer.IsEnabled)return;
            timer.Stop();
            try{save();}catch(Exception ex){output.Text="Falha ao salvar painel · "+ex.Message;}
        }
        timer.Tick+=(_,_)=>Flush();
        Closing+=(_,_)=>Flush();
        void Change(bool persist=true){
            data.CompactStats=mode.SelectedIndex==3;
            chart.IsEnabled=mode.SelectedIndex==2;
            data.Hud=hudStyle=new(data.CompactStats?1:mode.SelectedIndex,corner.SelectedIndex,size.SelectedIndex,color.SelectedIndex,
                (int)opacity.Value,chart.IsChecked==true,alerts.IsChecked==true);
            info.Text=$"Opacidade    {hudStyle.Opacity}%";
            syncDesign();RenderHud();gameBar?.ApplyPresentation();
            if(persist){timer.Stop();timer.Start();}
        }
        hudOpacity=opacity;hudChart=chart;updateHud=()=>Change();
        Change(false);
        RegisterBar(p);
        foreach(var box in new[]{mode,corner,size,color})box.SelectionChanged+=(_,_)=>Change();
        chart.Click+=(_,_)=>Change();alerts.Click+=(_,_)=>Change();opacity.ValueChanged+=(_,_)=>Change();
        var shortcut=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap});
        SourceInitialized+=(_,_)=>{
            var handle=new WindowInteropHelper(this).Handle;
            const int id=0x5201;
            if(!RegisterHotKey(handle,id,0x4003,0x77)){shortcut.Text="Ctrl + Alt + F8 indisponível. Use Alternar painel.";return;}
            shortcut.Text="Ctrl + Alt + F8    Mostrar ou ocultar o painel em jogos em janela ou sem bordas.";
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
                if(msg==0x312&&wp.ToInt32()==id){handled=true;if(gameBar!=null)gameBar.Close();ShowHud(hud==null);}
                return IntPtr.Zero;
            });
            Closed+=(_,_)=>UnregisterHotKey(handle,id);
        };
    }
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out System.Drawing.Rectangle bounds);
    static string GameWindowMode(int pid)
    {
        var window=GetForegroundWindow();
        if(GetWindowThreadProcessId(window,out var current)==0||current!=pid||!GetWindowRect(window,out var rect))return "";
        var screen=System.Windows.Forms.Screen.FromHandle(window).Bounds;
        // RECT stores right/bottom in the slots named Width/Height by System.Drawing.
        return rect.X<=screen.Left && rect.Y<=screen.Top && rect.Width>=screen.Right && rect.Height>=screen.Bottom
            ?"Ocupa a tela inteira":"Em janela";
    }
    void PositionHud()
    {
        if(hud==null)return;
        var area=SystemParameters.WorkArea;
        hud.Left=area.Left+Math.Max(0,hudStyle.Corner%2==0?18:area.Width-hud.ActualWidth-18);
        hud.Top=area.Top+Math.Max(0,hudStyle.Corner<2?18:area.Height-hud.ActualHeight-18);
    }
    void RenderHud()
    {
        if(hud==null||hudText==null)return;
        if(!Equals(hud.Tag,gaming.OverlaySurface)){
            hud.Tag=gaming.OverlaySurface;
            hud.Background=Backdrop(gaming.OverlaySurface);
            hudText.Effect=Shadow(gaming.OverlaySurface);
        }
        hud.Opacity=hudStyle.Opacity/100d*(gaming.AutoFade&&ownsBoost&&hudWarning.Length==0?.78:1);
        hudText.FontSize=11+3*hudStyle.Size;
        hudText.MaxWidth=gaming.CompactStats?SystemParameters.WorkArea.Width*.96:Math.Min(750,SystemParameters.WorkArea.Width*.8);
        hudText.TextWrapping=gaming.CompactStats?TextWrapping.NoWrap:TextWrapping.Wrap;
        hudText.Foreground=hudWarning.Length>0?Brushes.Salmon:hudStyle.Color switch{1=>Brushes.LightGreen,2=>Brushes.SkyBlue,3=>Appearance.Accent,_=>Brushes.White};
        var line=gaming.GameMetrics.ContainsKey(overlayGamePath??"")?Values(SessionMetrics):
            MinimalSession?hudLines[0]:gaming.CustomMetrics&&hudStyle.Mode!=0?Values(gaming.Metrics):
            gaming.CompactStats?hudCompact:hudLines[hudStyle.Mode];
        hudText.Text=(string.IsNullOrWhiteSpace(line)?"Aguardando dados":line)+(hudWarning.Length>0?"\n"+hudWarning:"");
        hudGraph.Visibility=!MinimalSession&&SessionMetrics.HasFlag(HudMetric.Fps)&&!gaming.CompactStats&&hudStyle.Mode==2&&hudStyle.Chart&&hudTimes.Length>1?Visibility.Visible:Visibility.Collapsed;
        if(hudGraph.Visibility==Visibility.Visible){
            hudGraph.Margin=new Thickness(12,0,12,8);hudGraph.Height=38;hudGraph.Width=240;
            hudGraph.Stroke=hudText.Foreground;hudGraph.StrokeThickness=1.5;
            hudGraph.Points=new PointCollection(hudTimes.Select((ms,i)=>new Point(i*2,37-Math.Min(50,ms)*.72)));
        }
        PositionHud();
    }
}
