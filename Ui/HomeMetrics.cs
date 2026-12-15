using Core;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace Ui;
public partial class MainWindow
{
    void HomeMetrics(){
        string processor=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")?.ToString()?.Trim()??"CPU";
        string graphics="Adaptador gráfico";
        try{graphics=GraphicsInfo.Adapters().OrderByDescending(x=>x.Type=="dedicada").FirstOrDefault()?.Name??graphics;}catch(Exception){}
        Action<double?,string> Gauge(int column,string label,string subtitle){
            Overview.ColumnDefinitions.Add(new ColumnDefinition());
            var box=Add(Overview,new Border{CornerRadius=new CornerRadius(13),Padding=new Thickness(13,11,13,11)});
            box.SetResourceReference(Border.BackgroundProperty,"PanelSurface");
            Grid.SetColumn(box,column);
            var row=new DockPanel();box.Child=row;
            var dial=new Grid{Width=54,Height=54,Margin=new Thickness(0,0,12,0)};
            row.Children.Add(dial);
            dial.Children.Add(new Ellipse{Stroke=Brushes.DimGray,StrokeThickness=3});
            var progress=new Ellipse{StrokeThickness=3,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-90)};
            progress.SetResourceReference(Shape.StrokeProperty,"Highlight");
            dial.Children.Add(progress);
            var value=new TextBlock{FontSize=13,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            dial.Children.Add(value);
            var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(body);
            body.Children.Add(new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,FontSize=16});
            var note=new TextBlock{Text=subtitle,FontSize=12,Foreground=Brushes.LightGray,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=subtitle};
            body.Children.Add(note);
            return (n,s)=>{
                value.Text=n.HasValue?$"{n:F0}%":"";
                progress.StrokeDashArray=new DoubleCollection{Math.Clamp(n??0,0,100)*Math.PI*.17,60};
                if(s!="")note.Text=s;
            };
        }
        var cpu=Gauge(0,"CPU",processor);
        var gpu=Gauge(1,"GPU",graphics);
        var ram=Gauge(2,"Memória","Uso do sistema");
        ram(Sensors.Memory().Usage,"");
        var meter=new BoostMeter();
        bool initial=true;
        var next=DateTime.MinValue;
        bool reading=false;
        timer.Tick+=async (_,_)=>{
            if(reading||!IsVisible||WindowState==WindowState.Minimized||!StartPanel.IsVisible||DateTime.UtcNow<next)return;
            reading=true;
            try{
                var sample=await Task.Run(()=>{
                    var info=new double?[6];
                    Nvidia.Read(info,out _,out var usage);
                    return meter.Read(usage);
                });
                if(stop.IsCancellationRequested)return;
                static double? P(string text)=>int.TryParse(text.TrimEnd('%'),out int n)?n:null;
                cpu(P(sample.Cpu),"");
                gpu(P(sample.Gpu),"");
                ram(Sensors.Memory().Usage,sample.Ram+" em uso");
            }catch(Exception ex){LogFailure("Resumo",ex);}
            finally{next=DateTime.UtcNow.AddSeconds(initial?1:4);initial=false;reading=false;}
        };
    }
}
