using Core;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Ui;

internal partial class DriverDialog : Window
{
    public DriverDialog(Window owner,string name,string version,string summary,string explanation,
        string technical,string? code=null,bool warning=false,bool suggestUpdate=false)
    {
        InitializeComponent();
        if(owner.IsVisible)Owner=owner;else WindowStartupLocation=WindowStartupLocation.CenterScreen;
        MaxHeight=Math.Max(260,SystemParameters.WorkArea.Height-36);
        DeviceName.Text=name;
        VersionLine.Text=version;
        Summary.Text=summary;
        Explanation.Text=explanation;
        Technical.Text=technical;
        Code.Text=code??"";
        if(warning){
            IconBox.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,"HighlightSurface");
            IconGlyph.Text="\uE7BA";
            IconGlyph.Foreground=Summary.Foreground=Code.Foreground;
        }
        if(suggestUpdate)OpenUpdate.Visibility=Visibility.Visible;
        Loaded+=(_,_)=>Done.Focus();
        SizeChanged+=(_,e)=>{
            if(e.PreviousSize.Height>0 && e.HeightChanged)Top-= (e.NewSize.Height-e.PreviousSize.Height)/2;
        };
    }

    public static DriverDialog Details(Window owner,Device d,string installed,string detail)
    {
        var code=d.ActiveProblem;
        string summary=code switch{
            28 when d.InfPath==null=>"Driver não instalado",
            28=>"Instalação incompleta",
            22=>"Dispositivo desativado",
            43=>"O dispositivo relatou uma falha",
            45=>"Dispositivo desconectado",
            10=>"Não foi possível iniciar o dispositivo",
            39=>"O Windows não carregou o driver",
            null=>"Nenhuma atualização encontrada",
            _=>"O Windows detectou um problema"
        };
        string explanation=code switch{
            28=>"A busca não encontrou um driver compatível. Confira as atualizações opcionais do Windows ou consulte o fabricante do dispositivo.",
            22=>"Se quiser usar este dispositivo, habilite-o no Gerenciador de Dispositivos.",
            45=>"Reconecte o dispositivo e faça um novo scan.",
            null=>detail,
            _=>"Confira o estado do dispositivo no Gerenciador de Dispositivos do Windows antes de atualizar o driver."
        };
        return new(owner,d.Name,installed=="Sem driver"?"Sem versão instalada":"Versão instalada   "+installed,
            summary,explanation,$"ID da instância\n{d.InstanceId}\n\nEstado no Windows\n{d.Diagnosis}"+
            (string.IsNullOrEmpty(d.Provider)?"":$"\n\nFornecedor\n{d.Provider}"),
            code.HasValue?$"Código {code}":null,code.HasValue,code==28);
    }

    public static void Failure(Window owner,string name,string operation,Exception ex)
    {
        if(ex is OperationCanceledException || !owner.IsVisible)return;
        int? error=(ex as Win32Exception)?.NativeErrorCode;
        bool extraction=ex is Win32Exception && ex.Message.StartsWith("Extração isolada",StringComparison.Ordinal);
        var summary=extraction?"Não foi possível extrair o pacote":"Operação interrompida";
        string explanation=extraction?
            "A verificação do pacote foi interrompida antes da instalação. Procure outra versão no Windows Update ou no site do fabricante.":
            MainWindow.Explain(ex);
        new DriverDialog(owner,name,operation,summary,explanation,$"{ex.GetType().Name}\n{ex.Message}",
            error.HasValue?$"Código {error}":null,true,extraction).ShowDialog();
    }

    public static bool Confirm(Window owner,string text,string section="MTinoco01")
    {
        var prompt=new DriverDialog(owner,"Confirmar ação","","",text,""){Title="Confirmar ação"};
        prompt.Section.Text=section;
        prompt.Summary.Visibility=prompt.VersionLine.Visibility=prompt.More.Visibility=Visibility.Collapsed;
        prompt.IconGlyph.Text="\uE9CE";
        prompt.Done.Content="Cancelar";
        prompt.Done.Style=(Style)owner.FindResource(typeof(System.Windows.Controls.Button));
        prompt.Proceed.Visibility=Visibility.Visible;
        prompt.Proceed.Click+=(_,_)=>prompt.DialogResult=true;
        return prompt.ShowDialog()==true;
    }
    public static void RestoreWarning(Window owner){
        var dialog=new DriverDialog(owner,"Game Booster","Sessão interrompida","Restauração pendente",
            "Restaure a sessão na próxima abertura do aplicativo.","",warning:true);
        dialog.Section.Text=dialog.Title="Game Booster";dialog.More.Visibility=Visibility.Collapsed;dialog.ShowDialog();
    }

    void DragHeader(object sender,MouseButtonEventArgs e){
        if(e.LeftButton==MouseButtonState.Pressed)DragMove();
    }
    void Dismiss(object sender,RoutedEventArgs e)=>Close();
    void Notice(string text){Feedback.Visibility=Visibility.Visible;Feedback.Text=text;}
    void CopyDetails(object sender,RoutedEventArgs e){
        try{
            Clipboard.SetText($"{DeviceName.Text}\n{VersionLine.Text}\n{Summary.Text}  {Code.Text}\n{Technical.Text}");
            Copy.Content="Detalhes copiados";Feedback.Visibility=Visibility.Collapsed;
        }
        catch(ExternalException){Notice("Selecione o texto acima e use Ctrl + C para copiar.");}
    }
    void ShowWindowsUpdate(object sender,RoutedEventArgs e){
        try{
            Process.Start(new ProcessStartInfo("ms-settings:windowsupdate-optionalupdates"){UseShellExecute=true});
            Close();
        }
        catch(Exception ex) when(ex is Win32Exception or InvalidOperationException){
            Notice("Abra o Windows Update nas Configurações do Windows e procure as atualizações opcionais.");
        }
    }
}
