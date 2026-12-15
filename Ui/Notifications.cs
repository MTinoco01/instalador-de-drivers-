using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Ui;

public partial class MainWindow
{
    readonly StackPanel feed=new();
    TabItem notifications=null!;
    int unread;
    void NotificationPage()
    {
        var panel=Page("Notificações","Notificações","Atividade desta sessão, com os eventos mais recentes primeiro.");
        notifications=Pages.Items.OfType<TabItem>().Last();
        var clear=Add(panel,new Button{Content="Limpar",HorizontalAlignment=HorizontalAlignment.Right});
        clear.Click+=(_,_)=>{events.Clear();DrawFeed();};
        panel.Children.Add(feed);
        DrawFeed();
    }
    void Notify(string message)
    {
        if(string.IsNullOrWhiteSpace(message))return;
        var text=message.Trim();
        if(events.Count>0&&events[0].EndsWith("    "+text,StringComparison.Ordinal))return;
        events.Insert(0,$"{DateTime.Now:T}    "+text[..Math.Min(650,text.Length)]);
        if(events.Count>40)events.RemoveAt(40);
        if(Pages.SelectedItem==notifications)DrawFeed();
        else {
            notifications.ToolTip=$"Notificações ({++unread})";
            notifications.Tag="\uEA8F";
        }
    }
    void DrawFeed(){
        unread=0;
        notifications.Tag="\uE7ED";notifications.ToolTip="Notificações";
        feed.Children.Clear();
        if(events.Count==0)LabelLine(feed,"Nenhum aviso nesta sessão.");
        foreach(var text in events)Add(feed,new Border{Style=(Style)FindResource("Tile"),
            Child=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,LineHeight=21}});
    }
    void FadePage(){
        if(!gaming.LightMonitoring&&SystemParameters.ClientAreaAnimation&&Pages.SelectedContent is FrameworkElement page)
            page.BeginAnimation(OpacityProperty,new DoubleAnimation(.7,1,TimeSpan.FromMilliseconds(140)){FillBehavior=FillBehavior.Stop});
    }
}
