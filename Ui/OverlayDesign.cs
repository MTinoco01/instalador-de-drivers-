using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ui;
public partial class MainWindow
{
    static readonly (HudMetric Key,string Label)[] Fields=[
        (HudMetric.Fps,"FPS"),(HudMetric.Low,"1% low"),(HudMetric.Cpu,"CPU"),(HudMetric.Gpu,"GPU"),
        (HudMetric.Ram,"RAM"),(HudMetric.Vram,"VRAM"),(HudMetric.Temperature,"Temperatura"),(HudMetric.Ping,"Ping")];
    static readonly string[] Backgrounds=["Sólido","Vidro","Sem fundo"];
    readonly Dictionary<HudMetric,string> readings=[];
    Action syncDesign=()=>{};
    HudMetric VisibleFields=>gaming.Hud.Mode==0?HudMetric.Fps:
        gaming.CustomMetrics?gaming.Metrics:
        gaming.CompactStats?HudMetric.Fps|HudMetric.Low|HudMetric.Temperature|HudMetric.Ping:
        HudMetric.All&~(gaming.Hud.Mode==1?HudMetric.Ping|HudMetric.Low:HudMetric.Ping);
    void Collect(BoostMeter.Sample sample,Sensors.Report report,string? fps,double? low,string temperatures,string ping){
        readings[HudMetric.Fps]=string.IsNullOrEmpty(fps)?"FPS N/D":fps;
        readings[HudMetric.Low]=low.HasValue?$"1% low {low:F0}":"1% low N/D";
        readings[HudMetric.Cpu]="CPU "+(sample.Cpu.Length==0?"N/D":sample.Cpu);
        readings[HudMetric.Gpu]="GPU "+(sample.Gpu.Length==0?"N/D":sample.Gpu);
        readings[HudMetric.Ram]="RAM "+(sample.Ram.Length==0?"N/D":sample.Ram);
        readings[HudMetric.Vram]=report.Capacity>0&&report.Vram.HasValue?$"VRAM {report.Vram*100/report.Capacity:F0}%":"VRAM N/D";
        readings[HudMetric.Temperature]=temperatures.Length>0?temperatures:"Temp. N/D";
        readings[HudMetric.Ping]=ping;
    }
    string Values(HudMetric mask,bool sample=false){
        string[] demo=["96 FPS","1% low 72","CPU 42%","GPU 87%","RAM 8 GiB","VRAM 62%","GPU 65 °C","Ping 24 ms"];
        return string.Join("  |  ",Fields.Select((item,i)=>!mask.HasFlag(item.Key)?null:
            sample?demo[i]:readings.GetValueOrDefault(item.Key,item.Label+" N/D")).Where(x=>x!=null));
    }
    static Brush Backdrop(int kind)=>kind switch{
        2=>Brushes.Transparent,
        1=>new LinearGradientBrush(Color.FromArgb(205,35,40,54),Color.FromArgb(164,10,12,20),65),
        _=>Appearance.Overlay
    };
    static DropShadowEffect? Shadow(int kind)=>kind==2?
        new DropShadowEffect{Color=Colors.Black,BlurRadius=4,ShadowDepth=1,Opacity=1}:null;
    Action DesignControls(Panel panel,bool overlay){
        var options=new StackPanel();
        var drawer=Add(panel,new Expander{Header="Fundo e métricas",Content=options});
        var surface=Add(options,new ComboBox{ItemsSource=Backgrounds,ToolTip="Fundo durante a partida"});
        var hidden=Add(options,new CheckBox{Content="Ocultar títulos e bordas"});
        var picks=Bar(options);
        var checks=new Dictionary<HudMetric,CheckBox>();
        var sample=Add(options,new TextBlock{Text="Prévia com valores de exemplo",Foreground=Brushes.LightGray,FontSize=12});
        var text=new TextBlock{TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold};
        var preview=Add(options,new Border{CornerRadius=new CornerRadius(9),Padding=new Thickness(10),Child=text});
        void Change(){
            syncDesign();RenderHud();gameBar?.ApplyPresentation();
            try{saveGaming();}catch(Exception ex){output.Text=Explain(ex);}
        }
        foreach(var item in Fields){
            var box=Add(picks,new CheckBox{Content=item.Label});
            checks[item.Key]=box;
            box.Click+=(_,_)=>{
                var next=box.IsChecked==true?VisibleFields|item.Key:VisibleFields&~item.Key;
                if(next==0){box.IsChecked=true;return;}
                gaming.CustomMetrics=true;gaming.Metrics=next;Change();
            };
        }
        var reset=Add(options,new Button{Content="Restaurar métricas do modo",Padding=new Thickness(6)});
        reset.Click+=(_,_)=>{gaming.CustomMetrics=false;gaming.Metrics=HudMetric.All;Change();};
        bool syncing=false;
        void Sync(){
            syncing=true;
            surface.SelectedIndex=gaming.OverlaySurface;
            hidden.IsChecked=gaming.HideChrome||gaming.OverlaySurface==2;
            hidden.IsEnabled=gaming.OverlaySurface!=2;
            reset.Visibility=gaming.CustomMetrics?Visibility.Visible:Visibility.Collapsed;
            var mask=VisibleFields;
            foreach(var pair in checks)pair.Value.IsChecked=mask.HasFlag(pair.Key);
            picks.IsEnabled=gaming.Hud.Mode!=0;
            sample.Text=gaming.Hud.Mode==0?"Só FPS. Mude o modo para escolher métricas.":"Prévia com valores de exemplo";
            text.Text=Values(mask,true);
            text.Foreground=gaming.Hud.Color switch{1=>Brushes.LightGreen,2=>Brushes.SkyBlue,3=>Appearance.Accent,_=>Brushes.White};
            text.FontSize=11+3*gaming.Hud.Size;
            preview.Background=Backdrop(gaming.OverlaySurface);preview.Opacity=gaming.Hud.Opacity/100d;
            syncing=false;
        }
        surface.SelectionChanged+=(_,_)=>{if(!syncing&&surface.SelectedIndex>=0){gaming.OverlaySurface=surface.SelectedIndex;Change();}};
        hidden.Click+=(_,_)=>{gaming.HideChrome=hidden.IsChecked==true;Change();};
        if(overlay)drawer.Expanded+=(_,_)=>drawer.BringIntoView();
        Sync();return Sync;
    }
}
