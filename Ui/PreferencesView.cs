using Core;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Ui;
public partial class MainWindow
{
    GameData gaming=new();
    Action saveGaming=()=>{};
    readonly List<string> events=[];
    record Backup(int Theme,HudOptions Hud,Dictionary<string,GameRule> Rules,List<string> Favorites,int Accent=0,Dictionary<string,int>? Targets=null);
    void Personalize(Panel panel)
    {
        LabelLine(panel,"Aparência e inicialização");
        var theme=Add(panel,new ComboBox{ItemsSource=new[]{"Grafite","Azul noturno","Preto"},SelectedIndex=Math.Clamp(gaming.Theme,0,2)});
        var color=Add(panel,new ComboBox{ItemsSource=new[]{"Destaque rubi","Destaque azul","Destaque violeta","Destaque verde"},SelectedIndex=Math.Clamp(gaming.Accent,0,3)});
        void Apply(){
            string[][] palettes=[["#FF8790","#39151C","#911C2D"],["#86CDFF","#142E4A","#1459A1"],["#CFACFF","#32214D","#7040AF"],["#7AE6BE","#0C392D","#116248"]];
            var brushes=new[]{"Highlight","HighlightSurface","HighlightButton"};
            for(int i=0;i<3;i++)Resources[brushes[i]]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(palettes[color.SelectedIndex][i]));
            string[] colors=["#0B0B0E","#0D182B","#000000"];
            Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[theme.SelectedIndex]));
        }
        Apply();
        color.SelectionChanged+=(_,_)=>{
            try{gaming.Accent=color.SelectedIndex;Apply();saveGaming();}catch(Exception ex){output.Text=ex.Message;}
        };
        theme.SelectionChanged+=(_,_)=>{
            try{gaming.Theme=theme.SelectedIndex;Apply();saveGaming();}catch(Exception ex){output.Text=ex.Message;}
        };
        const string path=@"Software\Microsoft\Windows\CurrentVersion\Run",name="MTinoco01 Game Booster";
        string command=$"\"{Environment.ProcessPath}\" --tray";
        var actions=Bar(panel);
        Local(actions,"Iniciar com o Windows",()=>{
            if(!Ask($"Iniciar esta versão na bandeja ao entrar no Windows?\n{Environment.ProcessPath}"))return "Cancelado.";
            using var key=Registry.CurrentUser.CreateSubKey(path);
            key.SetValue(name,command);
            return "Inicialização habilitada para esta versão.";
        });
        Local(actions,"Desativar inicialização",()=>{
            using var key=Registry.CurrentUser.OpenSubKey(path,true);
            key?.DeleteValue(name,false);
            return "Inicialização do Game Booster desativada.";
        });
        Local(actions,"Exportar perfis",()=>{
            var dialog=new SaveFileDialog{Filter="Configurações|*.json",FileName="Perfis-MTinoco01.json"};
            if(dialog.ShowDialog()!=true)return "Cancelado.";
            File.WriteAllBytes(dialog.FileName,JsonSerializer.SerializeToUtf8Bytes(new Backup(gaming.Theme,gaming.Hud,gaming.Rules,gaming.Favorites,gaming.Accent,gaming.Targets)));
            return "Perfis, favoritos e painel exportados. O arquivo inclui caminhos locais dos jogos.";
        });
        Local(actions,"Importar perfis",()=>{
            if(library.Length==0)return "Abra o Game Booster para detectar os jogos antes de importar.";
            if(GameBoost.Pending)return "Restaure a sessão antes de importar.";
            var file=new OpenFileDialog{Filter="Configurações|*.json"};
            if(file.ShowDialog()!=true)return "Cancelado.";
            if(new FileInfo(file.FileName).Length>1048576)return "Arquivo maior que 1 MiB.";
            var backup=JsonSerializer.Deserialize<Backup>(File.ReadAllBytes(file.FileName));
            if(backup==null||backup.Theme is <0 or >2||backup.Hud==null||backup.Favorites==null||backup.Rules==null||
                backup.Rules.Any(x=>x.Value==null||x.Value.Mode is <1 or >8))return "Configurações inválidas.";
            var accepted=library.Where(g=>backup.Rules.ContainsKey(g.Path)).ToArray();
            if(!Ask($"Importar painel, tema, favoritos e {accepted.Length} perfis de jogos detectados? A ativação automática dos perfis importados ficará desligada."))return "Cancelado.";
            foreach(var g in accepted)gaming.Rules[g.Path]=backup.Rules[g.Path] with{Auto=false};
            gaming.Favorites=library.Where(g=>backup.Favorites.Contains(g.Path)).Select(g=>g.Path).ToList();
            if(backup.Targets!=null)foreach(var game in library)
                if(backup.Targets.TryGetValue(game.Path,out var fps)&&fps is 60 or 90 or 120 or 144)gaming.Targets[game.Path]=fps;
            color.SelectedIndex=Math.Clamp(backup.Accent,0,3);
            gaming.Theme=backup.Theme;gaming.Hud=backup.Hud;saveGaming();theme.SelectedIndex=backup.Theme;
            return "Importado. Reabra o programa para atualizar o painel e a central.";
        });
        var list=Add(panel,new ListBox{MaxHeight=180});
        LabelLine(panel,"Notificações recentes desta janela. Falhas de operações ficam no registro local.");
        output.TextChanged+=(_,_)=>{
            string text=output.Text;
            if(text.Length==0||text.StartsWith("Em andamento"))return;
            string entry=$"{DateTime.Now:T}    "+text[..Math.Min(300,text.Length)];
            events.Insert(0,entry);
            if(events.Count>40)events.RemoveAt(40);
            list.ItemsSource=events.ToArray();
        };
        Local(actions,"Ver registro de erros",()=>{
            string file=Path.Combine(Storage.UserRoot,"erros.log");
            if(!File.Exists(file))return "Nenhum erro registrado.";
            var lines=File.ReadLines(file).TakeLast(40).Reverse().ToArray();
            Dispatcher.InvokeAsync(()=>list.ItemsSource=lines);
            return "Registro consultado.";
        });
        if(Environment.GetCommandLineArgs().Contains("--tray"))Loaded+=(_,_)=>ToTray();
    }
    static void LogFailure(string action,Exception ex){
        try{
            Directory.CreateDirectory(Storage.UserRoot);
            string file=Path.Combine(Storage.UserRoot,"erros.log");
            if(File.Exists(file)&&new FileInfo(file).Length>262144)File.Move(file,file+".old",true);
            File.AppendAllText(file,$"{DateTime.Now:g}    {action}    {ex.GetType().Name}    {ex.Message.ReplaceLineEndings(" ")}\n");
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
