using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Ui;

public partial class MainWindow
{
    GameOverlay? gameBar;
    Action? toggleBar;
    TextBox? pingHost;
    Button? pingStart,pingStop;
    CheckBox? pingContinuous;
    TextBlock? pingReport;
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    void RegisterBar(Panel panel){
        var tip=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        SourceInitialized+=(_,_)=>{
            var hwnd=new WindowInteropHelper(this).Handle;
            const int id=0x5202;
            bool registered=RegisterHotKey(hwnd,id,0x4003,0x47);
            tip.Text=registered?"Ctrl + Alt + G    Abrir ou recolher o overlay. Esc mantém os painéis fixados.":
                "Ctrl + Alt + G indisponível. Use Abrir overlay.";
            if(!registered)return;
            HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
                if(msg==0x312&&w==(IntPtr)id){handled=true;Dispatcher.InvokeAsync(()=>toggleBar?.Invoke());}
                return IntPtr.Zero;
            });
            Closed+=(_,_)=>UnregisterHotKey(hwnd,id);
        };
    }
    sealed partial class GameOverlay
    {
        readonly MainWindow main;
        readonly GameData data;
        readonly Action save;
        readonly Dictionary<string,Widget> widgets=[];
        readonly OverlayMixer mixer=new();
        readonly Canvas canvas=new();
        readonly StackPanel tools=new(){Orientation=Orientation.Horizontal};
        readonly TextBlock clock=Text("",14),feedback=Text("",13);
        readonly Window shell;
        readonly Border strip,foot;
        readonly IntPtr previous;
        string key;
        public void SessionKey(string path){key=path;}
        readonly double scale;
        readonly Rect area;
        readonly Brush accent,selected;
        bool ending,collapsed;
        public bool Confirm(string question)=>MessageBox.Show(shell,question,"Game Booster",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        public bool Editing=>!collapsed&&!ending;
        public bool HasPins=>widgets.Values.Any(w=>w.Pin&&w.Open);
        static readonly Brush light=ColorBrush("#EFF2FA"),dim=ColorBrush("#B3BBCB"),green=ColorBrush("#68E7B0"),line=ColorBrush("#393A45"),surface=ColorBrush("#FA171820");
        static SolidColorBrush ColorBrush(string value)=>new((Color)ColorConverter.ConvertFromString(value));
        static TextBlock Text(string text,double size=14,Brush? color=null)=>new(){
            Text=text,FontSize=size,Foreground=color??light,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap
        };
        static Border Box(UIElement content)=>new(){
            Child=content,Background=surface,BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15)
        };
        static Button Key(string glyph,string name,Action run){
            var b=new Button{Content=glyph,FontFamily=new("Segoe MDL2 Assets"),FontSize=16,Width=32,Height=32,ToolTip=name,
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),Foreground=dim};
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            b.Click+=(_,_)=>run();return b;
        }
        sealed class Widget(string id,Border card,StackPanel body,Button icon,Button pinButton,Button hide,double height)
        {
            public readonly string Id=id;
            public readonly Border Card=card;
            public readonly StackPanel Body=body;
            public readonly Button Icon=icon,PinButton=pinButton,HideButton=hide;
            public readonly double DefaultHeight=height;
            public bool Open,Pin;
            public Window? Floating;
            public readonly TextBlock Mini=Text(id,13);
        }
        public GameOverlay(MainWindow owner,GameData games,Action persist,string layout,IntPtr foreground,
            ComboBox profile,ComboBox target,Func<string> change,Action authorize,Func<(string status,bool locked,bool canAuthorize)> state){
            main=owner;data=games;save=persist;key=layout;previous=foreground;
            accent=(Brush)owner.FindResource("Highlight");selected=(Brush)owner.FindResource("HighlightSurface");
            var screen=System.Windows.Forms.Screen.FromHandle(foreground).Bounds;
            var dpi=VisualTreeHelper.GetDpi(owner);
            area=new Rect(screen.Left/dpi.DpiScaleX,screen.Top/dpi.DpiScaleY,screen.Width/dpi.DpiScaleX,screen.Height/dpi.DpiScaleY);
            scale=Math.Min(1,Math.Min(area.Width/850,area.Height/720));
            // The active screen anchors saved coordinates. Neighbouring screens can host panels too.
            var bounds=System.Windows.Forms.SystemInformation.VirtualScreen;
            var desktop=new Canvas();
            canvas.Width=area.Width;canvas.Height=area.Height;
            canvas.Background=ColorBrush("#63040912");
            Canvas.SetLeft(canvas,area.Left-bounds.Left/dpi.DpiScaleX);
            Canvas.SetTop(canvas,area.Top-bounds.Top/dpi.DpiScaleY);
            desktop.Children.Add(canvas);
            shell=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowInTaskbar=false,
                AllowsTransparency=true,Background=Brushes.Transparent,
                Left=bounds.Left/dpi.DpiScaleX,Top=bounds.Top/dpi.DpiScaleY,
                Width=bounds.Width/dpi.DpiScaleX,Height=bounds.Height/dpi.DpiScaleY,Content=desktop,Title="MTinoco01 | Game Booster"};
            shell.PreviewKeyDown+=(_,e)=>{
                if(e.Key==System.Windows.Input.Key.Escape&&e.OriginalSource is not ComboBox{IsDropDownOpen:true}){e.Handled=true;Collapse();}
            };
            shell.Closing+=(_,e)=>{if(!ending){e.Cancel=true;shell.Dispatcher.InvokeAsync(Collapse);}};
            var brand=Text("Game Booster",15);
            brand.FontWeight=FontWeights.SemiBold;brand.Margin=new Thickness(12,0,16,0);
            tools.Children.Add(brand);
            void Divider()=>tools.Children.Add(new Border{Width=1,Height=22,Margin=new Thickness(5,0,5,0),Background=line});
            Divider();
            strip=Box(tools);strip.Padding=new Thickness(6);canvas.Children.Add(strip);
            feedback.Text="Arraste pelo título   |   Ajuste pelas bordas   |   Esc para jogar";
            feedback.MaxWidth=490;feedback.Foreground=dim;
            foot=Box(feedback);foot.Padding=new Thickness(17,9,17,9);canvas.Children.Add(foot);
            foot.SizeChanged+=(_,_)=>{
                Canvas.SetLeft(foot,(area.Width-foot.ActualWidth*scale)/2);
                Canvas.SetTop(foot,area.Height-foot.ActualHeight*scale-14*scale);
            };
            Performance();Booster(profile,target,change,authorize,state);Audio();Network();BackgroundApps();Options();
            Divider();
            clock.Margin=new Thickness(10,0,10,0);tools.Children.Add(clock);
            tools.Children.Add(Key("\uE72C","Redefinir posições e tamanhos",()=>Arrange(true)));
            tools.Children.Add(Key("\uE711","Voltar ao jogo (Esc)",Collapse));
            foreach(var item in new[]{strip,foot}){
                item.LayoutTransform=new ScaleTransform(scale,scale);Panel.SetZIndex(item,100000);
            }
            // A click on the background must not change edit mode or the pinned panels.
        }
        int z;
        Widget Card(string id,string glyph,double height){
            Widget w=null!;
            var icon=Key(glyph,id,()=>{w.Open=!w.Open;Paint(w);if(w.Open&&id=="Áudio")loadAudio?.Invoke();});
            icon.Width=42;icon.Height=40;icon.FontSize=19;icon.Margin=new Thickness(2,0,2,0);
            tools.Children.Add(icon);
            var box=new DockPanel();
            var header=new DockPanel{Background=Brushes.Transparent,Height=45,Margin=new Thickness(16,0,8,0),Cursor=Cursors.SizeAll};
            var pin=Key("\uE718","Fixar "+id,()=>{w.Pin=!w.Pin;Paint(w);});
            var hide=Key("\uE711","Ocultar "+id,()=>{w.Open=false;Paint(w);});
            hide.FontSize=12;pin.FontSize=14;
            foreach(var b in new[]{hide,pin}){DockPanel.SetDock(b,Dock.Right);header.Children.Add(b);}
            var symbol=Text(glyph,16,accent);symbol.FontFamily=new("Segoe MDL2 Assets");symbol.Margin=new Thickness(0,0,9,0);
            header.Children.Add(symbol);
            var name=Text(id,15);name.FontWeight=FontWeights.SemiBold;header.Children.Add(name);
            DockPanel.SetDock(header,Dock.Top);box.Children.Add(header);
            var body=new StackPanel{Margin=new Thickness(16,4,16,12)};
            box.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,5,5)});
            var layer=new Grid{Children={box}};
            var card=Box(layer);card.Width=318;card.Height=height;card.LayoutTransform=new ScaleTransform(scale,scale);
            canvas.Children.Add(card);widgets[id]=w=new(id,card,body,icon,pin,hide,height);
            AddGrips(w,layer);
            card.PreviewMouseDown+=(_,_)=>Panel.SetZIndex(card,++z);
            Point? down=null;
            header.MouseLeftButtonDown+=(_,e)=>{
                var p=e.GetPosition(canvas);down=new Point(p.X-Canvas.GetLeft(card),p.Y-Canvas.GetTop(card));
                header.CaptureMouse();Panel.SetZIndex(card,++z);e.Handled=true;
            };
            header.MouseMove+=(_,e)=>{
                if(down is not Point start||!header.IsMouseCaptured)return;
                var p=e.GetPosition(canvas);Move(w,p.X-start.X,p.Y-start.Y);
            };
            header.MouseLeftButtonUp+=(_,_)=>{down=null;header.ReleaseMouseCapture();};
            return w;
        }
        void Paint(Widget w){
            w.Card.Visibility=w.Open?Visibility.Visible:Visibility.Hidden;
            if(w.Open)Panel.SetZIndex(w.Card,++z);
            w.Icon.Background=w.Open?selected:Brushes.Transparent;w.Icon.Foreground=w.Open?accent:dim;
            w.PinButton.Background=w.Pin?selected:Brushes.Transparent;w.PinButton.Foreground=w.Pin?accent:dim;
            w.PinButton.ToolTip=(w.Pin?"Desafixar ":"Fixar ")+w.Id;
            System.Windows.Automation.AutomationProperties.SetName(w.PinButton,(string)w.PinButton.ToolTip);
        }
        static void Move(Widget w,double x,double y){
            Canvas.SetLeft(w.Card,x);
            Canvas.SetTop(w.Card,y);
        }

        void AddGrips(Widget w,Grid layer){
            var card=w.Card;
            foreach(int dx in new[]{-1,0,1})
            foreach(int dy in new[]{-1,0,1}){
                if(dx==0&&dy==0)continue;
                bool corner=dx!=0&&dy!=0;
                var handle=new Border{
                    Background=Brushes.Transparent,
                    HorizontalAlignment=dx<0?HorizontalAlignment.Left:dx>0?HorizontalAlignment.Right:HorizontalAlignment.Stretch,
                    VerticalAlignment=dy<0?VerticalAlignment.Top:dy>0?VerticalAlignment.Bottom:VerticalAlignment.Stretch,
                    Width=dx==0?double.NaN:corner?14:6,Height=dy==0?double.NaN:corner?14:6,
                    Margin=new Thickness(dx==0?14:0,dy==0?14:0,dx==0?14:0,dy==0?14:0),
                    Cursor=dx==0?Cursors.SizeNS:dy==0?Cursors.SizeWE:dx==dy?Cursors.SizeNWSE:Cursors.SizeNESW
                };
                Point start=default;
                Rect original=default;
                handle.MouseLeftButtonDown+=(_,e)=>{
                    start=e.GetPosition(canvas);
                    original=new Rect(Canvas.GetLeft(card),Canvas.GetTop(card),card.Width*scale,card.Height*scale);
                    handle.CaptureMouse();e.Handled=true;
                };
                handle.MouseMove+=(_,e)=>{
                    if(!handle.IsMouseCaptured)return;
                    Resize(w,original,e.GetPosition(canvas)-start,dx,dy);
                };
                handle.MouseLeftButtonUp+=(_,e)=>{handle.ReleaseMouseCapture();e.Handled=true;};
                layer.Children.Add(handle);
            }
        }
        void Resize(Widget w,Rect original,Vector delta,int dx,int dy){
            double width=Math.Max(218,(original.Width+dx*delta.X)/scale);
            double height=Math.Max(112,(original.Height+dy*delta.Y)/scale);
            w.Card.Width=width;w.Card.Height=height;
            Move(w,dx<0?original.Right-width*scale:original.Left,dy<0?original.Bottom-height*scale:original.Top);
        }
        void Arrange(bool reset){
            var saved=reset?null:data.Panels.GetValueOrDefault(key)??data.Panels.GetValueOrDefault("default");
            double x=area.Width*.035,right=area.Width-x-318*scale,y=Math.Max(80*scale,(area.Height-548*scale)/2);
            int i=0;
            foreach(var w in widgets.Values){
                var spot=saved?.GetValueOrDefault(w.Id);
                w.Open=spot?.Open??i<2;w.Pin=w.Id!="Ajustes" && (spot?.Pin??i==0);
                w.Card.Width=spot is {Width:>=218}?spot.Width:318;
                w.Card.Height=spot is {Height:>=112}?spot.Height:w.DefaultHeight;
                if(spot!=null)Move(w,spot.X*area.Width,spot.Y*area.Height);
                else Move(w,i switch{0 or 3=>x,1 or 2=>right,_=>(area.Width-318*scale)/2},
                    i switch{2=>y+259*scale,3=>y+330*scale,5=>y+280*scale,_=>y});
                Paint(w);i++;
            }
        }
        void Persist(){
            data.Panels[key]=widgets.Values.ToDictionary(w=>w.Id,w=>new PanelSpot(Canvas.GetLeft(w.Card)/area.Width,Canvas.GetTop(w.Card)/area.Height,w.Open,w.Pin,w.Card.Width,w.Card.Height));
            try{save();}catch(Exception ex){main.output.Text="Não foi possível salvar o overlay. "+ex.Message;}
        }
        public void Show(bool pinsOnly){
            Arrange(false);
            if(widgets["Áudio"] is {Open:true} audio && (!pinsOnly||audio.Pin)){loadAudio?.Invoke();nextAudio=Environment.TickCount64+2500;}
            if(pinsOnly){Tick();Collapse();return;}
            shell.Show();shell.Activate();shell.UpdateLayout();
            foreach(var item in new[]{strip,foot})Canvas.SetLeft(item,(area.Width-item.ActualWidth*scale)/2);
            Canvas.SetTop(strip,12*scale);Canvas.SetTop(foot,area.Height-foot.ActualHeight*scale-14*scale);
            Tick();
        }
        public void Collapse(){
            if(!Editing)return;
            bool wasOpen=shell.IsVisible;
            if(wasOpen){Persist();shell.Hide();}
            collapsed=true;
            if(widgets["Áudio"] is not {Open:true,Pin:true})mixer.Dispose();
            foreach(var w in widgets.Values.Where(w=>w.Pin&&w.Open)){
                bool compact=data.CompactPins;
                Border content;
                if(compact){
                    content=Box(w.Mini);content.Padding=new Thickness(11,7,11,7);
                    w.Mini.FontSize=12+data.Hud.Size*2;
                    content.MaxWidth=w.Card.Width;
                    content.Opacity=w.Card.Opacity;
                    content.LayoutTransform=new ScaleTransform(scale,scale);
                }else{
                    canvas.Children.Remove(w.Card);
                    w.PinButton.Visibility=w.HideButton.Visibility=Visibility.Collapsed;
                    content=w.Card;
                }
                var window=new Window{ShowInTaskbar=false,ShowActivated=false,Topmost=true,AllowsTransparency=true,Background=Brushes.Transparent,
                    ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,Content=content,SizeToContent=SizeToContent.WidthAndHeight,
                    Left=area.Left+Canvas.GetLeft(w.Card),Top=area.Top+Canvas.GetTop(w.Card)};
                w.Floating=window;
                window.SourceInitialized+=(_,_)=>{
                    var hwnd=new WindowInteropHelper(window).Handle;
                    SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x20|0x08000000|0x80);
                };
                window.Show();
            }
            if(wasOpen&&previous!=IntPtr.Zero&&IsWindow(previous))SetForegroundWindow(previous);
            if(!HasPins)Close();
        }
        public void Close(){
            if(ending)return;
            if(Editing)Persist();ending=true;
            foreach(var w in widgets.Values)w.Floating?.Close();
            mixer.Dispose();shell.Close();
            if(main.gameBar==this)main.gameBar=null;
        }
    }
}
