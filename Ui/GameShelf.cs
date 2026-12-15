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
                @"Assets\StoreLogo.png",@"Assets\Square150x150Logo.png"}){
                if(LocalCover(Path.Combine(root,name)) is {} found)return found;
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
    void Shelf(Panel shelf,ComboBox picker,Expander drawer){
        shelf.Children.Clear();
        var items=library.Select(g=>(game:g,last:gaming.History.LastOrDefault(h=>Autopilot.Matches(h,g)),
            star:gaming.Favorites.Contains(g.Path))).OrderByDescending(x=>x.star).ThenByDescending(x=>x.last?.Start).Take(12).ToArray();
        shelf.Visibility=items.Length==0?Visibility.Collapsed:Visibility.Visible;
        if(items.Length==0)return;
        shelf.Children.Add(new TextBlock{Text=items.Any(x=>x.star||x.last!=null)?"Favoritos e recentes":"Jogos encontrados",
            FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,7,0,8)});
        var cards=new StackPanel{Orientation=Orientation.Horizontal};
        var scroll=new ScrollViewer{Content=cards,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        shelf.Children.Add(scroll);
        var waiting=new List<(Image image,GameEntry game,FrameworkElement card)>();
        void VisibleCovers(){
            if(!scroll.IsVisible||scroll.ViewportWidth<=0)return;
            foreach(var (image,game,card) in waiting){
                if(image.Tag!=null||!card.IsVisible||!card.IsDescendantOf(scroll))continue;
                var x=card.TranslatePoint(new Point(),scroll).X;
                if(x<scroll.ViewportWidth&&x+card.ActualWidth>0)_=Artwork(image,game);
            }
        }
        scroll.ScrollChanged+=(_,_)=>VisibleCovers();
        scroll.IsVisibleChanged+=(_,_)=>{if(scroll.IsVisible)Dispatcher.InvokeAsync(VisibleCovers);};
        foreach(var (game,last,star) in items){
            var row=new DockPanel{Width=197,Height=70};
            var thumb=new Grid{Width=55,ClipToBounds=true,Background=Appearance.Selected,Margin=new Thickness(0,0,10,0)};
            thumb.Children.Add(new TextBlock{Text="\uE7FC",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=25,
                Foreground=Appearance.Accent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            var image=new Image{Stretch=Stretch.UniformToFill,Height=70};
            thumb.Children.Add(image);row.Children.Add(thumb);
            var label=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Width=127};
            label.Children.Add(new TextBlock{Text=(star?"★  ":"")+game.Store,Foreground=Appearance.Accent,FontSize=11});
            label.Children.Add(new TextBlock{Text=game.Title,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,2,0,2)});
            label.Children.Add(new TextBlock{Text=last==null?"Ver perfil":last.Start.ToLocalTime().ToString("dd/MM · HH:mm"),FontSize=12,Foreground=Brushes.LightGray});
            row.Children.Add(label);
            var button=new Button{Content=row,Padding=new Thickness(5),Margin=new Thickness(0,0,10,5),ToolTip=game.Title+" | Ver perfil"};
            System.Windows.Automation.AutomationProperties.SetName(button,game.Title);
            button.Click+=(_,_)=>{picker.SelectedItem=game;drawer.IsExpanded=true;picker.BringIntoView();};
            cards.Children.Add(button);waiting.Add((image,game,button));
        }
        scroll.Loaded+=(_,_)=>VisibleCovers();
    }
}
