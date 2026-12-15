using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Ui;

// XAML uses DynamicResource. The controls built in code keep the same brushes across theme changes.
internal static class Appearance
{
    internal static readonly SolidColorBrush Accent=new(), Selected=new(), Primary=new(), Emblem=new(), Overlay=new();
    internal static readonly LinearGradientBrush Banner=new(Colors.Black,Colors.Black,0);
    static Color Hex(string color)=>(Color)ColorConverter.ConvertFromString(color);
    static Color Blend(Color a,Color b,double t)=>Color.FromRgb(
        (byte)Math.Round(a.R+(b.R-a.R)*t),(byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t));

    internal static bool ValidHex(string? value)=>value is {Length:7}&&value[0]=='#'&&value.Skip(1).All(Uri.IsHexDigit);
    internal static Color WindowsColor(){
        if(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM","AccentColor",null) is int n)
            return Color.FromRgb((byte)n,(byte)(n>>8),(byte)(n>>16));
        var c=SystemParameters.WindowGlassColor;
        return Color.FromRgb(c.R,c.G,c.B);
    }
    internal static void Apply(int theme,int accent,string custom,int intensity){
        var strength=Math.Clamp(intensity,0,100)/100d;
        var resources=Application.Current.Resources;
        var (text,bright,button)=accent switch{
            1=>("#91D4FF","#3BAAFF","#165BA6"),
            2=>("#D3B5FF","#B780FF","#7141AE"),
            3=>("#80EBC1","#26DDA0","#10694E"),
            _=>("#FF929E","#FF465F","#A32039")
        };
        var (background,panel,side)=theme switch{
            1=>("#0B1321","#141F32","#101A2A"),
            2=>("#000000","#090909","#040404"),
            _=>("#0B0B0E","#17171B","#101013")
        };
        var page=Hex(background);var tile=Hex(panel);var glow=Hex(bright);var action=Hex(button);
        var ink=Hex(text);
        if(accent is 4 or 5){
            glow=accent==4?WindowsColor():Hex(ValidHex(custom)?custom:"#38BDF8");
            static double Light(Color c)=>.2126*c.R+.7152*c.G+.0722*c.B;
            ink=Light(glow)<177?Blend(glow,Colors.White,(177-Light(glow))/(255-Light(glow))):glow;
            action=Light(glow)>97?Blend(Colors.Black,glow,97/Light(glow)):glow;
            if(Light(action)<50)action=Blend(action,Colors.White,.21);
            if(Light(glow)<60)glow=Blend(glow,Colors.White,.32);
        }
        Accent.Color=ink;Primary.Color=action;
        resources["GlowOpacity"]=strength;
        Selected.Color=Blend(tile,action,.38);
        Emblem.Color=Blend(tile,action,.67);
        Overlay.Color=Color.FromArgb(250,tile.R,tile.G,tile.B);
        Banner.GradientStops[0].Color=Selected.Color;
        Banner.GradientStops[1].Color=tile;
        void Set(string key,Color value)=>resources[key]=new SolidColorBrush(value);
        Set("Highlight",Accent.Color);Set("HighlightButton",action);Set("HighlightSurface",Selected.Color);
        Set("AccentEdge",glow);Set("AccentHover",Blend(tile,action,.53));
        Set("AccentPressed",Blend(tile,action,.78));
        Set("PageSurface",page);Set("PanelSurface",tile);Set("SideSurface",Hex(side));
        Set("RaisedSurface",Blend(tile,Colors.White,.065));
        Set("MutedEdge",Blend(tile,Colors.White,.14));
        Set("ScanTick",Blend(tile,glow,.37));
        resources["ScanCenter"]=theme==2?page:Blend(page,action,.36*strength);
        resources["PageColor"]=page;
        resources["ScanGlow"]=glow;
        resources["ScanMiddle"]=Blend(glow,action,.72);
        resources["ScanEnd"]=Blend(action,page,.27);
        resources["FaceLight"]=Blend(tile,glow,.085);
        resources["FaceDark"]=Blend(page,tile,.4);
        foreach(var key in new[]{"SystemAccentColorPrimaryBrush","AccentFillColorDefaultBrush",
            "SystemControlHighlightAccentBrush","AccentTextFillColorPrimaryBrush","SystemAccentColorLight2Brush"})
            Set(key,Accent.Color);
        Set("AccentFillColorSecondaryBrush",Blend(Accent.Color,glow,.25));
        Set("AccentFillColorTertiaryBrush",Blend(Accent.Color,glow,.5));
        Set("TextOnAccentFillColorPrimaryBrush",Colors.Black);
    }

    internal static void Frame(Window window){
        var content=(UIElement)window.Content;
        window.Content=null;
        bool resize=window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        WindowChrome.SetWindowChrome(window,new WindowChrome{
            CaptionHeight=34,ResizeBorderThickness=new Thickness(resize?5:0),
            GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false
        });
        var root=new DockPanel();
        root.SetResourceReference(Panel.BackgroundProperty,"PageSurface");
        var bar=new DockPanel{Height=38,Background=Brushes.Black,LastChildFill=true};
        DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
        Button Command(string icon,string name,Action run){
            var b=new Button{Content=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=11,
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                Width=46,ToolTip=name,Focusable=false};
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            WindowChrome.SetIsHitTestVisibleInChrome(b,true);
            b.Click+=(_,_)=>run();
            DockPanel.SetDock(b,Dock.Right);bar.Children.Add(b);
            return b;
        }
        Command("\uE8BB","Fechar",window.Close);
        if(resize){
            var max=Command("\uE922","Maximizar",()=>window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
            void Sync(){
                bool full=window.WindowState==WindowState.Maximized;
                max.Content=full?"\uE923":"\uE922";max.ToolTip=full?"Restaurar":"Maximizar";
                System.Windows.Automation.AutomationProperties.SetName(max,(string)max.ToolTip);
            }
            window.StateChanged+=(_,_)=>Sync();Sync();
        }
        if(window.ResizeMode!=ResizeMode.NoResize)Command("\uE921","Minimizar",()=>window.WindowState=WindowState.Minimized);
        bar.Children.Add(new TextBlock{Text="\uE9D9",FontFamily=new FontFamily("Segoe MDL2 Assets"),
            VerticalAlignment=VerticalAlignment.Center,FontSize=17,Margin=new Thickness(16,0,10,0),Foreground=Accent});
        var caption=new TextBlock{FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
            Foreground=Brushes.Gainsboro,Margin=new Thickness(0,0,12,0)};
        if(window is MainWindow)caption.Text="MTinoco01   |   Atualizador local";
        else caption.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Title"){Source=window});
        caption.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("Title"){Source=window});
        bar.Children.Add(caption);
        root.Children.Add(content);window.Content=root;
    }
}
