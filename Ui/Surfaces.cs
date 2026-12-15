using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Ui;
public partial class MainWindow
{
    bool Motion=>!ownsBoost&&!gaming.LightMonitoring&&SystemParameters.ClientAreaAnimation&&
        IsVisible&&WindowState!=WindowState.Minimized;
    readonly DispatcherTimer toastTime=new(){Interval=TimeSpan.FromSeconds(4)};
    readonly TextBlock toastText=new(){TextWrapping=TextWrapping.Wrap,MaxHeight=63,LineHeight=20,
        Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
    readonly Border toast=new(){Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Right,
        VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(20,20,24,36),Padding=new Thickness(16,12,16,12),
        CornerRadius=new CornerRadius(12),Width=345,IsHitTestVisible=false,BorderThickness=new Thickness(1)};
    static void Reveal(UIElement target,int duration=185){
        target.BeginAnimation(OpacityProperty,new DoubleAnimation(.36,1,TimeSpan.FromMilliseconds(duration)){
            EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void InstallSurfaces(DockPanel layout){
        Content=null;
        var layers=new Grid();Content=layers;
        layout.LayoutTransform=pageScale;layers.Children.Add(layout);
        toast.SetResourceReference(Border.BackgroundProperty,"RaisedSurface");
        toast.BorderBrush=Appearance.Selected;
        var line=new DockPanel();
        line.Children.Add(new TextBlock{Text="\uE7ED",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=19,
            Foreground=Appearance.Accent,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});
        line.Children.Add(toastText);toast.Child=line;layers.Children.Add(toast);
        toastTime.Tick+=(_,_)=>{toastTime.Stop();toast.Visibility=Visibility.Collapsed;};
        Closed+=(_,_)=>toastTime.Stop();
        void AnimationState(){
            var tag=Motion&&StartPanel.IsVisible&&!ScanButton.IsEnabled?"spin":null;
            if(!Equals(ScanButton.Tag,tag))ScanButton.Tag=tag;
            if(WindowState==WindowState.Minimized||!IsVisible)toast.Visibility=Visibility.Collapsed;
        }
        StateChanged+=(_,_)=>AnimationState();
        StartPanel.IsVisibleChanged+=(_,_)=>AnimationState();
        ScanButton.IsEnabledChanged+=(_,_)=>AnimationState();
        timer.Tick+=(_,_)=>{if(scanning)AnimationState();};
        if(Environment.GetCommandLineArgs().Contains("--tray"))return;
        Loaded+=(_,_)=>{
            if(!Motion)return;
            var brand=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            brand.Children.Add(new TextBlock{Text="\uE9D9",FontSize=52,FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=Appearance.Accent,HorizontalAlignment=HorizontalAlignment.Center});
            brand.Children.Add(new TextBlock{Text="MTinoco01",FontSize=33,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,0)});
            var splash=new Border{Background=Brushes.Black,Child=brand,IsHitTestVisible=false};
            layers.Children.Add(splash);
            var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(230)){BeginTime=TimeSpan.FromMilliseconds(340)};
            fade.Completed+=(_,_)=>layers.Children.Remove(splash);
            splash.BeginAnimation(OpacityProperty,fade);
        };
    }
    void Toast(string text){
        if(!IsVisible||WindowState==WindowState.Minimized||!IsActive||ownsBoost)return;
        toastText.Text=text.Length>122?text[..119]+"…":text;
        toast.Visibility=Visibility.Visible;
        if(Motion)Reveal(toast);
        toastTime.Stop();toastTime.Start();
    }
    internal static string Explain(Exception error)=>error switch{
        UnauthorizedAccessException=>"O Windows negou acesso. Confira as permissões e tente novamente.",
        System.IO.FileNotFoundException=>"Arquivo não encontrado. Confira o caminho ou selecione o arquivo novamente.",
        System.IO.DirectoryNotFoundException=>"A pasta não está disponível. Confira a unidade ou escolha outra pasta.",
        TimeoutException=>"A consulta demorou demais. Confira a conexão e tente novamente.",
        System.Net.Http.HttpRequestException=>"A fonte online não respondeu. Verifique a conexão ou use a pesquisa local.",
        OperationCanceledException=>"Operação cancelada.",
        _=>error.Message
    };
}

