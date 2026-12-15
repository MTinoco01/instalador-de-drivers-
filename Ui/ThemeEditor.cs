using Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ui;

public partial class MainWindow
{
    Action<ThemePreset> loadTheme=null!;
    ThemePreset CurrentTheme()=>new(gaming.Theme,gaming.Accent,gaming.CustomColor,gaming.Glow,gaming.UiScale);
    readonly ScaleTransform pageScale=new();
    void ScaleInterface(){
        var requested=Math.Clamp(gaming.UiScale,85,130)/100d;
        var fit=Math.Min(Math.Max(840,ActualWidth)/840,Math.Max(580,ActualHeight)/580);
        pageScale.ScaleX=pageScale.ScaleY=Math.Min(requested,fit);
    }

    void AppearanceSettings(Panel panel){
        var p=new StackPanel();
        Add(panel,new Border{Style=(Style)FindResource("Tile"),Child=p});
        p.Children.Add(new TextBlock{Text="Aparência",FontSize=19,FontWeight=FontWeights.SemiBold});
        var row=Bar(p);
        var theme=Add(row,new ComboBox{MinWidth=157,ToolTip="Fundo",ItemsSource=new[]{"Grafite","Azul noturno","Preto AMOLED"}});
        var color=Add(row,new ComboBox{MinWidth=174,ToolTip="Cor de destaque",ItemsSource=new[]{"Destaque rubi","Destaque azul","Destaque violeta","Destaque verde","Cor do Windows","Personalizada"}});
        Add(row,new Border{Width=32,Height=30,Background=Appearance.Accent,CornerRadius=new CornerRadius(8)});
        var custom=Bar(p);
        var hex=Add(custom,new TextBox{Width=110,MaxLength=7,ToolTip="Hexadecimal #RRGGBB"});
        var rgb=new List<TextBox>();
        foreach(var channel in new[]{"R","G","B"}){
            Add(custom,new TextBlock{Text=channel,VerticalAlignment=VerticalAlignment.Center});
            rgb.Add(Add(custom,new TextBox{Width=60,MaxLength=3,ToolTip=channel+" de 0 a 255"}));
        }
        var validation=Add(p,new TextBlock{Foreground=Brushes.Orange,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed});
        Slider Range(string name,int min,int max,out TextBlock label){
            var line=new DockPanel{Margin=new Thickness(0,5,8,4)};p.Children.Add(line);
            label=new TextBlock{Width=188,VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(label);
            var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=5,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,ToolTip=name};
            line.Children.Add(slider);return slider;
        }
        var glow=Range("Intensidade do brilho",0,100,out var glowLabel);
        var scale=Range("A escala se adapta ao espaço da janela",85,130,out var scaleLabel);
        var presets=Bar(p);
        Add(presets,new TextBlock{Text="Meus temas",VerticalAlignment=VerticalAlignment.Center});
        var names=Add(presets,new ComboBox{IsEditable=true,MinWidth=200,MaxWidth=255,ToolTip="Digite um nome para salvar ou escolha um tema"});
        var save=Add(presets,new Button{Content="Salvar tema",Padding=new Thickness(14,8,14,8)});
        var remove=Add(presets,new Button{Content="Excluir",Padding=new Thickness(14,8,14,8)});
        bool sync=false;
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        void Flush(){
            delay.Stop();
            try{saveGaming();}catch(Exception ex){output.Text="Não foi possível salvar a aparência. "+ex.Message;}
        }
        delay.Tick+=(_,_)=>Flush();
        Closing+=(_,_)=>{if(delay.IsEnabled)Flush();};
        void Apply(bool saveChanges=true){
            if(sync)return;
            gaming.Theme=theme.SelectedIndex;gaming.Accent=color.SelectedIndex;
            gaming.Glow=(int)glow.Value;gaming.UiScale=(int)scale.Value;
            glowLabel.Text=$"Brilho   {gaming.Glow}%";scaleLabel.Text=$"Tamanho da interface   {gaming.UiScale}%";
            custom.Visibility=gaming.Accent==5?Visibility.Visible:Visibility.Collapsed;
            if(gaming.Accent!=5)validation.Visibility=Visibility.Collapsed;
            Appearance.Apply(gaming.Theme,gaming.Accent,gaming.CustomColor,gaming.Glow);
            ScaleInterface();
            if(saveChanges){delay.Stop();delay.Start();}
        }
        void SetRgb(){
            var c=(Color)ColorConverter.ConvertFromString(gaming.CustomColor);
            rgb[0].Text=c.R.ToString();rgb[1].Text=c.G.ToString();rgb[2].Text=c.B.ToString();
        }
        void Edit(bool fromHex){
            if(sync)return;
            string value=hex.Text.Trim().ToUpperInvariant();
            if(!value.StartsWith('#'))value="#"+value;
            if(!fromHex)value=rgb.All(t=>byte.TryParse(t.Text,out _))?
                "#"+string.Concat(rgb.Select(t=>byte.Parse(t.Text).ToString("X2"))):"";
            validation.Text="Use seis dígitos hexadecimais ou valores RGB entre 0 e 255.";
            validation.Visibility=Appearance.ValidHex(value)?Visibility.Collapsed:Visibility.Visible;
            if(!Appearance.ValidHex(value))return;
            gaming.CustomColor=value;
            sync=true;if(fromHex)SetRgb();else hex.Text=value;sync=false;Apply();
        }
        void Select(ThemePreset preset,bool persist){
            sync=true;
            theme.SelectedIndex=Math.Clamp(preset.Theme,0,2);color.SelectedIndex=Math.Clamp(preset.Accent,0,5);
            gaming.CustomColor=Appearance.ValidHex(preset.Hex)?preset.Hex:"#38BDF8";
            hex.Text=gaming.CustomColor;SetRgb();
            glow.Value=Math.Clamp(preset.Glow,0,100);scale.Value=Math.Clamp(preset.Scale,85,130);
            validation.Visibility=Visibility.Collapsed;sync=false;Apply(persist);
        }
        loadTheme=preset=>Select(preset,true);
        Select(CurrentTheme(),false);
        hex.TextChanged+=(_,_)=>Edit(true);
        foreach(var field in rgb)field.TextChanged+=(_,_)=>Edit(false);
        theme.SelectionChanged+=(_,_)=>Apply();color.SelectionChanged+=(_,_)=>Apply();
        scale.ValueChanged+=(_,_)=>Apply();glow.ValueChanged+=(_,_)=>Apply();
        SizeChanged+=(_,_)=>ScaleInterface();
        Activated+=(_,_)=>{if(gaming.Accent==4)Apply(false);};
        void ListNames(){names.ItemsSource=gaming.Themes.Keys.Order().ToArray();remove.IsEnabled=false;}
        ListNames();
        names.SelectionChanged+=(_,_)=>{
            remove.IsEnabled=names.SelectedItem!=null;
            if(names.SelectedItem is string key&&gaming.Themes.GetValueOrDefault(key) is {} preset)loadTheme(preset);
        };
        save.Click+=(_,_)=>{
            var key=names.Text.Trim();
            if(key.Length is <1 or >40){Notify("Digite um nome de 1 a 40 caracteres para o tema.");names.Focus();return;}
            if(validation.Visibility==Visibility.Visible)return;
            if(gaming.Themes.ContainsKey(key)&&!Ask($"Substituir o tema {key}?"))return;
            gaming.Themes[key]=CurrentTheme();ListNames();names.SelectedItem=key;Flush();
        };
        remove.Click+=(_,_)=>{
            if(names.SelectedItem is string key&&Ask($"Excluir o tema {key}?")){
                gaming.Themes.Remove(key);ListNames();names.Text="";Flush();
            }
        };
    }
}
