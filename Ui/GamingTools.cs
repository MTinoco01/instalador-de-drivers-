using Core;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Ui;

public partial class MainWindow
{
    Forms.NotifyIcon? tray;
    Window? hud;
    TextBlock? hudText;
    Action? finishRecord;
    void ToTray()
    {
        if(tray==null){
            tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,Text="Game Booster · MTinoco01"};
            void Open(){if(compactFloat)ShowHud(false);Show();WindowState=WindowState.Normal;Activate();tray.Visible=false;}
            tray.DoubleClick+=(_,_)=>Open();
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir",null,(_,_)=>Open());
            menu.Items.Add("Sair e restaurar",null,(_,_)=>{Open();Close();});
            tray.ContextMenuStrip=menu;
        }
        tray.Visible=true;Hide();
    }
    void ShowHud(bool visible)
    {
        if(!visible){compactFloat=false;hud?.Close();hud=null;hudText=null;return;}
        if(hud!=null)return;
        hudText=new TextBlock{FontSize=14,Foreground=Brushes.White,Margin=new Thickness(12,8,12,8),Text="Game Booster · aguardando dados"};
        hud=new Window{Topmost=true,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
            ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,Left=18,Top=18,
            AllowsTransparency=true,Background=new SolidColorBrush(Color.FromArgb(215,15,18,25))};
        hud.SourceInitialized+=(_,_)=>{
            var h=new System.Windows.Interop.WindowInteropHelper(hud).Handle;
            SetWindowLongW(h,-20,GetWindowLongW(h,-20)|0x20|0x08000000|0x80);
        };
        hudGraph=new();hud.Content=new StackPanel{Children={hudText,hudGraph}};
        hud.SizeChanged+=(_,_)=>PositionHud();
        RenderHud();
        hud.Show();
    }
    [DllImport("user32.dll")]static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")]static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
    static async Task<string> ExecuteTool(string exe,string args)
    {
        if(!File.Exists(exe))return "Ferramenta não instalada.";
        using var proc=Process.Start(new ProcessStartInfo(exe,args){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true})!;
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try{await proc.WaitForExitAsync(limit.Token);}
        catch(OperationCanceledException){return "Sem resposta após 45 s. Confira o estado do serviço.";}
        string result=(await stdout+" "+await stderr).Replace("\0","").Trim();
        return result.Length>0?result:proc.ExitCode==0?"Comando concluído.":"Falha no comando · "+proc.ExitCode;
    }
    void Maintenance(Panel panel,Func<GameApp[]> selection)
    {
        LabelLine(panel,"Ações manuais · salve seu trabalho. Encerramentos não são desfeitos no fim da partida.");
        var bar=Bar(panel);
        Local(bar,"Fechar marcados",()=>{
            var chosen=selection();
            if(chosen.Length==0)return "Marque aplicativos em Segundo plano.";
            if(!Ask("Solicitar o fechamento das janelas abaixo? Salve seu trabalho antes de continuar.\n"+string.Join("\n",chosen.Select(a=>a.ToString()))))return "Cancelado.";
            int sent=0;
            foreach(var app in chosen){
                try{
                    using var p=Process.GetProcessById(app.Pid);
                    if(p.Id!=Environment.ProcessId && GameBoost.Running(app) && p.CloseMainWindow())sent++;
                }catch(Exception){}
            }
            return $"Fechamento solicitado a {sent} de {chosen.Length} janelas. Nenhum processo foi forçado.";
        });
        var docker=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Docker\Docker\resources\bin\docker.exe");
        var wsl=Path.Combine(Environment.SystemDirectory,"wsl.exe");
        ButtonFor(bar,"Ver Docker e WSL",async ()=>"Docker Desktop · "+await ExecuteTool(docker,"desktop status")+"\nWSL · "+await ExecuteTool(wsl,"--list --running --quiet"));
        ButtonFor(bar,"Parar Docker",()=>Ask("Parar o Docker Desktop e interromper os contêineres?")?ExecuteTool(docker,"desktop stop"):Task.FromResult("Cancelado."));
        ButtonFor(bar,"Iniciar Docker",()=>ExecuteTool(docker,"desktop start"));
        ButtonFor(bar,"Desligar WSL",()=>Ask("Encerrar todas as distribuições WSL? Isso interrompe tarefas Linux e pode afetar o Docker.")?ExecuteTool(wsl,"--shutdown"):Task.FromResult("Cancelado."));
        LabelLine(panel,"Inicialização do usuário · programas registrados em Run. A mudança permanece após a sessão.");
        var startup=Add(panel,new ComboBox());
        const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string approved=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        string[] names=[];
        void Load()
        {
            using var key=Registry.CurrentUser.OpenSubKey(run);
            using var flags=Registry.CurrentUser.OpenSubKey(approved);
            names=key?.GetValueNames().Where(x=>x.Length>0).Order().ToArray()??[];
            startup.ItemsSource=names.Select(n=>n+(flags?.GetValue(n) is byte[]{Length:>0} b && b[0]==3?" · desativado":" · habilitado")).ToArray();
            if(names.Length>0)startup.SelectedIndex=0;
        }
        var startupBar=Bar(panel);
        foreach(bool enable in new[]{false,true})Local(startupBar,enable?"Habilitar":"Desabilitar",()=>{
            if(startup.SelectedIndex<0)return "Selecione uma entrada.";
            string name=names[startup.SelectedIndex];
            if(!Ask($"{(enable?"Habilitar":"Desabilitar")} {name} na próxima entrada no Windows?"))return "Cancelado.";
            using var key=Registry.CurrentUser.CreateSubKey(approved);
            if(key.GetValue(name) is byte[] old && (old.Length!=12||old[0] is not (2 or 3)))return "Essa entrada é gerenciada pelo Windows.";
            var flag=new byte[12];flag[0]=enable?(byte)2:(byte)3;
            if(!enable)BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(flag,4);
            key.SetValue(name,flag,RegistryValueKind.Binary);
            Load();return "Preferência de inicialização atualizada.";
        });
        Local(startupBar,"Atualizar lista",()=>{Load();return "Lista atualizada.";});
        try{Load();}catch(Exception ex){LabelLine(panel,ex.Message);}
    }
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr buffer,ref int size,bool order,int family,int table,int reserved);
    static string TcpApps()
    {
        int size=0;
        GetExtendedTcpTable(IntPtr.Zero,ref size,false,2,5,0);
        if(size<4 || size>16000000)return "Tabela TCP indisponível.";
        var ptr=Marshal.AllocHGlobal(size);
        try{
            if(GetExtendedTcpTable(ptr,ref size,false,2,5,0)!=0)return "Conexões mudaram. Atualize novamente.";
            var names=new List<string>();
            int count=Math.Min(Marshal.ReadInt32(ptr),(size-4)/24);
            for(int i=0;i<count;i++){
                int pos=4+24*i;
                if(Marshal.ReadInt32(ptr,pos)!=5 || (Marshal.ReadInt32(ptr,pos+12)&255)==127)continue;
                try{using var p=Process.GetProcessById(Marshal.ReadInt32(ptr,pos+20));names.Add(p.ProcessName);}
                catch(ArgumentException){}
            }
            return names.Count==0?"Sem conexões TCP IPv4 externas estabelecidas.":string.Join("   ·   ",names.GroupBy(n=>n).OrderByDescending(g=>g.Count()).Take(12).Select(g=>$"{g.Key} ({g.Count()})"));
        }finally{Marshal.FreeHGlobal(ptr);}
    }
    string networkLive="";
    void NetworkTools(Panel panel,GameData data,Action save)
    {
        LabelLine(panel,"Informe o IP ou nome do servidor. O teste mede respostas ICMP. Alguns servidores bloqueiam esse tráfego.");
        var host=Add(panel,new TextBox{Text="1.1.1.1",Padding=new Thickness(8)});
        var result=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var controls=Bar(panel);
        var continuous=Add(panel,new CheckBox{Content="Monitorar continuamente até clicar em Parar (últimas 60 amostras)"});
        var log=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        void History()=>log.Text=string.Join("\n",data.Connections.TakeLast(5).Reverse());
        History();
        ButtonFor(controls,"Verificar DNS",async ()=>{
            var name=host.Text.Trim();
            if(Uri.CheckHostName(name)!=UriHostNameType.Dns)return "Informe um nome de servidor em vez de um IP.";
            var watch=Stopwatch.StartNew();
            var ips=await System.Net.Dns.GetHostAddressesAsync(name,stop.Token).WaitAsync(TimeSpan.FromSeconds(6));
            result.Text=$"Resolução em {watch.ElapsedMilliseconds} ms    "+string.Join(", ",ips.Select(ip=>ip.ToString()).Take(4));
            return "Consulta DNS concluída. A resposta pode estar em cache.";
        });
        var start=Add(controls,new Button{Content="Testar estabilidade · 20 amostras"});
        var cancel=Add(controls,new Button{Content="Parar",IsEnabled=false});
        CancellationTokenSource? testing=null;
        pingHost=host;pingStart=start;pingStop=cancel;pingContinuous=continuous;pingReport=result;
        cancel.Click+=(_,_)=>testing?.Cancel();
        start.Click+=async (_,_)=>{
            var address=host.Text.Trim();
            if(Uri.CheckHostName(address)==UriHostNameType.Unknown){result.Text="Destino inválido.";return;}
            bool monitor=continuous.IsChecked==true;
            continuous.IsEnabled=start.IsEnabled=host.IsEnabled=false;cancel.IsEnabled=true;
            using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);testing=scope;
            var samples=new Latency();
            try{
                using var ping=new Ping();
                for(int i=0;monitor||i<20;i++){
                    var reply=await ping.SendPingAsync(address,TimeSpan.FromSeconds(2),cancellationToken:scope.Token);
                    samples.Add(reply.Status==IPStatus.Success?reply.RoundtripTime:null);
                    networkLive=result.Text=samples.Report();
                    if(monitor||i<19)await Task.Delay(monitor?2000:750,scope.Token);
                }
            }catch(OperationCanceledException){result.Text=samples.Report()+" · interrompido";}
            catch(Exception ex){result.Text="Teste indisponível · "+ex.GetBaseException().Message;}
            finally{
                testing=null;continuous.IsEnabled=start.IsEnabled=host.IsEnabled=true;cancel.IsEnabled=false;
                networkLive="";
                if(!stop.IsCancellationRequested){
                    data.Connections.Add($"{DateTime.Now:g}    {address}    {result.Text}");
                    data.Connections=data.Connections.TakeLast(30).ToList();History();
                    try{save();}catch(Exception ex){output.Text=ex.Message;}
                }
            }
        };
        var tcp=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        Local(controls,"Aplicativos conectados",()=>{tcp.Text=TcpApps();return "Quantidade de conexões TCP IPv4 por aplicativo. A contagem não indica volume de tráfego.";});
        Local(controls,"Tráfego por processo",()=>{Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"resmon.exe")){UseShellExecute=false});return "Abra Rede no Monitor de Recursos para consultar bytes por processo.";});
    }
}
