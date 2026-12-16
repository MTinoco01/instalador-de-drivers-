using Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ui;
public partial class MainWindow
{
    readonly Dictionary<string,BitmapImage?> artwork=new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim decodeSlots=new(2);
    static BitmapImage? FindArtwork(GameEntry game,string? chosen){
        var direct=LocalCover(chosen)??LocalCover(game.Artwork);
        if(direct!=null)return direct;
        try{
            var root=game.FileOnly?Path.GetDirectoryName(game.Path):game.Path;
            if(string.IsNullOrEmpty(root)||root.StartsWith(@"\\")||!Path.IsPathFullyQualified(root))return null;
            foreach(var name in new[]{"cover.jpg","cover.png","header.jpg","poster.jpg","boxart.png",
                @"Content\Assets\StoreLogo.png",@"Content\Assets\Square150x150Logo.png",
                @"Assets\StoreLogo.png",@"Assets\Square150x150Logo.png"}){
                if(LocalCover(Path.Combine(root,name)) is {} found)return found;
            }
            if(game.Store is "Epic" or "GOG Games" && Directory.Exists(root)){
                foreach(var file in Directory.EnumerateFiles(root,"*.ico").Take(3))
                    if(LocalCover(file) is {} logo)return logo;
            }
        }catch(Exception e)when(e is ArgumentException or IOException or UnauthorizedAccessException){}
        return null;
    }
    async Task Artwork(Image image,GameEntry game){
        string? chosen=gaming.Covers.GetValueOrDefault(game.Path);
        var key=game.Path+"|"+chosen+"|"+game.Artwork;
        image.Tag=key;
        if(!artwork.TryGetValue(key,out var art)){
            await decodeSlots.WaitAsync();
            try{
                if(stop.IsCancellationRequested||!Equals(image.Tag,key))return;
                if(!image.IsVisible){image.Tag=null;return;}
                if(!artwork.TryGetValue(key,out art)){
                    art=await Task.Run(()=>FindArtwork(game,chosen));
                    if(artwork.Count>=28)artwork.Remove(artwork.Keys.First());
                    artwork[key]=art;
                }
            }finally{decodeSlots.Release();}
        }
        if(!Equals(image.Tag,key)||stop.IsCancellationRequested)return;
        image.Source=art;
        if(image.Parent is DockPanel)image.Width=art==null?0:100;
    }
    sealed class GameGrid : System.Windows.Controls.Primitives.UniformGrid
    {
        protected override Size MeasureOverride(Size available){
            const double cellWidth=256; // Inclui o espaço entre os cartões.
            Columns=double.IsFinite(available.Width)?Math.Max(1,(int)(available.Width/cellWidth)):1;
            return base.MeasureOverride(available);
        }
    }

    bool ChooseCover(GameEntry game){
        var file=new Microsoft.Win32.OpenFileDialog{Filter="Capa local|*.png;*.jpg;*.jpeg"};
        if(file.ShowDialog()!=true)return false;
        if(LocalCover(file.FileName)==null)throw new InvalidDataException("Use uma imagem local de até 12 MiB.");
        gaming.Covers[game.Path]=file.FileName;saveGaming();artwork.Clear();
        return true;
    }
    string shelfQuery="",shelfFilter="Todos";
    void Shelf(Panel shelf,ComboBox picker,Expander drawer,Action<GameEntry> play){
        shelf.Children.Clear();
        var items=library.Select(g=>(game:g,last:gaming.History.LastOrDefault(h=>Autopilot.Matches(h,g)),
            star:gaming.Favorites.Contains(g.Path))).OrderByDescending(x=>x.star).ThenByDescending(x=>x.last?.Start).ToArray();
        shelf.Visibility=items.Length==0?Visibility.Collapsed:Visibility.Visible;
        if(items.Length==0)return;
        var header=new DockPanel{Margin=new Thickness(0,10,8,10)};
        shelf.Children.Add(header);
        var filters=new[]{"Todos","Favoritos","Recentes","Ocultos"}.Concat(items.Select(x=>x.game.Store).Distinct().Order()).ToArray();
        var filter=new ComboBox{ItemsSource=filters,SelectedItem=filters.Contains(shelfFilter)?shelfFilter:"Todos",Width=136,ToolTip="Filtrar jogos"};
        DockPanel.SetDock(filter,Dock.Right);header.Children.Add(filter);
        var search=new TextBox{Text=shelfQuery,Width=164,Padding=new Thickness(8,5,8,5),Margin=new Thickness(8,0,8,0),ToolTip="Buscar por jogo ou loja"};
        System.Windows.Automation.AutomationProperties.SetName(search,"Buscar jogos");
        var hint=new TextBlock{Text="Buscar jogos",IsHitTestVisible=false,Foreground=Brushes.Gray,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(9,0,0,0)};
        var input=new Grid{Margin=search.Margin};search.Margin=new Thickness(0);
        input.Children.Add(search);input.Children.Add(hint);
        DockPanel.SetDock(input,Dock.Right);header.Children.Add(input);
        var heading=new TextBlock{FontSize=17,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        header.Children.Add(heading);
        var cards=new GameGrid();
        shelf.Children.Add(cards);
        var waiting=new List<(Image image,GameEntry game,FrameworkElement card)>();
        ScrollViewer? scroll=null;
        void VisibleCovers(){
            if(scroll==null||!cards.IsVisible||!cards.IsDescendantOf(scroll))return;
            var top=cards.TranslatePoint(new Point(),scroll).Y;
            foreach(var (image,game,card) in waiting){
                if(image.Tag!=null||!card.IsVisible)continue;
                var y=top+VisualTreeHelper.GetOffset(card).Y;
                if(y<scroll.ViewportHeight&&y+card.ActualHeight>0)_=Artwork(image,game);
            }
        }
        void OnScroll(object sender,ScrollChangedEventArgs e)=>VisibleCovers();
        cards.Loaded+=(_,_)=>{
            for(var parent=VisualTreeHelper.GetParent(cards);parent!=null;parent=VisualTreeHelper.GetParent(parent)){
                if(parent is not ScrollViewer viewer)continue;
                scroll=viewer;
                scroll.ScrollChanged+=OnScroll;
                VisibleCovers();
                break;
            }
        };
        cards.Unloaded+=(_,_)=>{
            if(scroll!=null)scroll.ScrollChanged-=OnScroll;
            scroll=null;
        };
        cards.SizeChanged+=(_,_)=>VisibleCovers();
        // Aguarde o segundo clique antes de rolar a página até o perfil.
        var delay=new System.Windows.Threading.DispatcherTimer{
            Interval=TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime)};
        Button? pending=null;
        void OpenProfile(){
            delay.Stop();
            pending=null;
            drawer.IsExpanded=true;
            picker.BringIntoView();
        }
        delay.Tick+=(_,_)=>OpenProfile();
        cards.Unloaded+=(_,_)=>{delay.Stop();pending=null;};
        void Filter(){
            delay.Stop();pending=null;
            shelfQuery=search.Text;shelfFilter=filter.SelectedItem as string??"Todos";
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            int count=0;
            for(int i=0;i<items.Length;i++){
                var (game,last,star)=items[i];
                bool show=gaming.HiddenGames.Contains(game.Path)==(shelfFilter=="Ocultos")&&
                    game.ToString().Contains(shelfQuery.Trim(),StringComparison.CurrentCultureIgnoreCase)&&
                    (shelfFilter switch{"Favoritos"=>star,"Recentes"=>last!=null,"Todos" or "Ocultos"=>true,_=>game.Store==shelfFilter});
                cards.Children[i].Visibility=show?Visibility.Visible:Visibility.Collapsed;
                if(show)count++;
            }
            heading.Text=count==0?"Nenhum jogo":$"Biblioteca de jogos   |   {count}";
            cards.Visibility=count==0?Visibility.Collapsed:Visibility.Visible;
            Dispatcher.InvokeAsync(VisibleCovers,System.Windows.Threading.DispatcherPriority.Loaded);
        }
        foreach(var (game,last,star) in items){
            var row=new DockPanel{Height=100};
            var thumb=new Grid{Width=76,ClipToBounds=true,Background=Appearance.Selected,Margin=new Thickness(0,0,12,0)};
            thumb.Children.Add(new TextBlock{Text="\uE7FC",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=32,
                Foreground=Appearance.Accent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            var image=new Image{Stretch=Stretch.UniformToFill,Height=100};
            thumb.Children.Add(image);row.Children.Add(thumb);
            var label=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            label.Children.Add(new TextBlock{Text=(star?"★  ":"")+game.Store,Foreground=Appearance.Accent,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis});
            label.Children.Add(new TextBlock{Text=game.Title,FontSize=16,FontWeight=FontWeights.SemiBold,
                TextWrapping=TextWrapping.Wrap,LineHeight=22,MaxHeight=44,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,4,0,4)});
            var played=gaming.Played(game);
            label.Children.Add(new TextBlock{Text=last==null&&played.TotalSeconds==0?"Ver perfil":$"{(int)played.TotalHours}h {played.Minutes}min jogados",FontSize=13,Foreground=Brushes.LightGray});
            row.Children.Add(label);
            var button=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Padding=new Thickness(8),Margin=new Thickness(0,0,8,8),ToolTip=game.Title+" | Clique para ver o perfil | Clique duas vezes para jogar com Boost"};
            System.Windows.Automation.AutomationProperties.SetName(button,game.Title);
            int clicks=0;
            button.PreviewMouseLeftButtonDown+=(_,e)=>{
                delay.Stop();
                clicks=pending==button?e.ClickCount:1;
                pending=null;
            };
            button.PreviewKeyDown+=(_,_)=>clicks=0;
            button.Click+=(_,_)=>{
                var count=clicks;
                clicks=0;
                picker.SelectedItem=game;
                if(count==2)play(game);
                else if(count==0)OpenProfile();
                else{pending=button;delay.Start();}
            };
            var menu=new ContextMenu{MinWidth=184,Foreground=Brushes.White};
            menu.SetResourceReference(Control.BackgroundProperty,"PanelSurface");
            menu.SetResourceReference(Control.BorderBrushProperty,"MutedEdge");
            button.ContextMenu=menu;
            void Option(string title,Action run){
                var item=new MenuItem{Header=title};
                item.Click+=(_,_)=>{
                    delay.Stop();pending=null;
                    picker.SelectedItem=game;
                    try{run();}catch(Exception ex){output.Text=Explain(ex);}
                };
                menu.Items.Add(item);
            }
            Option("Jogar com Boost",()=>play(game));
            Option("Configurar perfil",OpenProfile);
            void Toggle(List<string> paths){
                if(!paths.Remove(game.Path))paths.Add(game.Path);
                saveGaming();Shelf(shelf,picker,drawer,play);
            }
            Option(star?"Remover dos favoritos":"Favoritar",()=>Toggle(gaming.Favorites));
            Option("Alterar capa",()=>{if(ChooseCover(game))Shelf(shelf,picker,drawer,play);});
            Option(gaming.HiddenGames.Contains(game.Path)?"Mostrar na biblioteca":"Ocultar",()=>Toggle(gaming.HiddenGames));
            button.ContextMenuOpening+=(_,_)=>{delay.Stop();pending=null;};
            cards.Children.Add(button);waiting.Add((image,game,button));
        }
        search.TextChanged+=(_,_)=>Filter();
        filter.SelectionChanged+=(_,_)=>Filter();
        Filter();
    }
}
