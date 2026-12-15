using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ui;

public partial class MainWindow
{
    void AddDeviceControls(Panel page,Panel buttons)
    {
        var body=new StackPanel();
        var tile=Add(page,new Border{Style=(Style)FindResource("Tile"),Child=body,Visibility=Visibility.Collapsed});
        void Section(string name,Action<Panel> build)
        {
            Local(buttons,name,()=>{
                body.Children.Clear();
                tile.Visibility=Visibility.Visible;
                Add(body,new TextBlock{Text=name,FontSize=20,FontWeight=FontWeights.SemiBold});
                try{build(body);}
                catch(Exception ex){LabelLine(body,"Não foi possível carregar os controles. "+ex.Message);throw;}
                tile.BringIntoView();
                return name+" · painel aberto.";
            });
        }
        Section("Som",SoundPanel);
        Section("Rede",NetworkPanel);
        Section("Tela",ScreenPanel);
    }

    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow,uint mask,out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow,int role,out IAudioDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioDevice
    {
        void Activate(ref Guid id,uint context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object endpoint);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void RegisterControlChangeNotify(IntPtr callback);
        void UnregisterControlChangeNotify(IntPtr callback);
        void GetChannelCount(out uint channels);
        void SetMasterVolumeLevel(float db,IntPtr context);
        void SetMasterVolumeLevelScalar(float volume,IntPtr context);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float volume);
        void SetChannelVolumeLevel(uint channel,float db,IntPtr context);
        void SetChannelVolumeLevelScalar(uint channel,float volume,IntPtr context);
        void GetChannelVolumeLevel(uint channel,out float db);
        void GetChannelVolumeLevelScalar(uint channel,out float volume);
        void SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,IntPtr context);
        void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
    }
    static IVolume DefaultVolume()
    {
        var type=Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"),true)!;
        var devices=(IDeviceEnumerator)Activator.CreateInstance(type)!;
        devices.GetDefaultAudioEndpoint(0,1,out var device);
        var id=typeof(IVolume).GUID;
        device.Activate(ref id,23,IntPtr.Zero,out var endpoint);
        return (IVolume)endpoint;
    }
    void SoundPanel(Panel panel)
    {
        var label=Add(panel,new TextBlock());
        var slider=Add(panel,new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true});
        var mute=Add(panel,new CheckBox{Content="Silenciar saída padrão"});
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        bool syncing=false;
        void RefreshVolume()
        {
            delay.Stop();
            var volume=DefaultVolume();
            volume.GetMasterVolumeLevelScalar(out float level);
            volume.GetMute(out bool silent);
            slider.IsEnabled=mute.IsEnabled=true;
            syncing=true;
            try
            {
                slider.Value=Math.Round(level*100);
                label.Text=$"Volume da saída padrão · {slider.Value:F0}%";
                mute.IsChecked=silent;
            }
            finally{syncing=false;}
        }
        void Change(Action<IVolume> apply)
        {
            try{apply(DefaultVolume());}
            catch(Exception ex)
            {
                output.Text="Falha ao ajustar o áudio. "+ex.Message;
                try{RefreshVolume();}catch(COMException){slider.IsEnabled=mute.IsEnabled=false;}
            }
        }
        void Commit()
        {
            if(!delay.IsEnabled)return;
            delay.Stop();
            Change(volume=>volume.SetMasterVolumeLevelScalar((float)(slider.Value/100),IntPtr.Zero));
        }
        slider.ValueChanged+=(_,_)=>{
            if(syncing)return;
            label.Text=$"Volume da saída padrão · {slider.Value:F0}%";
            delay.Stop();
            delay.Start();
        };
        delay.Tick+=(_,_)=>Commit();
        slider.AddHandler(System.Windows.Input.Mouse.MouseUpEvent,
            new System.Windows.Input.MouseButtonEventHandler((_,_)=>Commit()),true);
        slider.Unloaded+=(_,_)=>delay.Stop();
        mute.Click+=(_,_)=>Change(volume=>volume.SetMute(mute.IsChecked==true,IntPtr.Zero));
        var bar=Bar(panel);
        Local(bar,"Atualizar",()=>{RefreshVolume();return "Volume atual carregado.";});
        RefreshVolume();
    }
    void NetworkPanel(Panel panel)
    {
        var adapters=Add(panel,new ComboBox{DisplayMemberPath="Name"});
        var more=Add(panel,new CheckBox{Content="Mostrar também adaptadores locais e virtuais sem gateway"});
        var info=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var result=Add(panel,new TextBlock{TextWrapping=TextWrapping.Wrap});
        static System.Net.IPAddress? Gateway(NetworkInterface nic)=>nic.GetIPProperties().GatewayAddresses
            .Select(g=>g.Address).FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork);
        adapters.SelectionChanged+=(_,_)=>{
            result.Text="";
            if(adapters.SelectedItem is not NetworkInterface nic)return;
            var props=nic.GetIPProperties();
            var ips=props.UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork).Select(a=>a.Address);
            info.Text=$"{nic.Description}\nIPv4   {string.Join(", ",ips)}     Gateway   {Gateway(nic)?.ToString()??"—"}\nDNS   {string.Join(", ",props.DnsAddresses.Cast<System.Net.IPAddress>())}";
        };
        void Reload()
        {
            var previous=(adapters.SelectedItem as NetworkInterface)?.Id;
            var list=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType!=NetworkInterfaceType.Loopback &&
                n.OperationalStatus==OperationalStatus.Up && (more.IsChecked==true ||
                n.GetIPProperties().GatewayAddresses.Any(g=>!g.Address.Equals(System.Net.IPAddress.Any) &&
                    !g.Address.Equals(System.Net.IPAddress.IPv6Any)))).OrderByDescending(n=>Gateway(n)!=null).ToArray();
            adapters.ItemsSource=list;
            if(list.Length>0)adapters.SelectedItem=list.FirstOrDefault(n=>n.Id==previous)??list[0];
            else info.Text=more.IsChecked==true?"Nenhuma conexão ativa.":"Nenhuma conexão com gateway. Marque a opção acima para ver os demais adaptadores.";
        }
        var bar=Bar(panel);
        more.Click+=(_,_)=>{
            try{Reload();}catch(NetworkInformationException ex){output.Text=ex.Message;}
        };
        Local(bar,"Atualizar",()=>{Reload();return "Conexões atualizadas.";});
        ButtonFor(bar,"Testar gateway",async ()=>{
            var nic=Pick<NetworkInterface>(adapters);
            if(Gateway(nic) is not {} address)return "A conexão não tem gateway IPv4.";
            using var ping=new Ping();
            var reply=await ping.SendPingAsync(address,2000);
            string message=reply.Status==IPStatus.Success?$"{nic.Name} · resposta em {reply.RoundtripTime} ms":$"{nic.Name} · sem resposta ({reply.Status}). O roteador pode bloquear ping.";
            if(adapters.SelectedItem==nic)result.Text=message;
            return message;
        });
        ButtonFor(bar,"Limpar cache DNS do PC",async ()=>{
            using var process=Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"ipconfig.exe"),"/flushdns"){
                UseShellExecute=false,CreateNoWindow=true})!;
            await process.WaitForExitAsync();
            return process.ExitCode==0?"Cache DNS do Windows limpo.":"O Windows não permitiu limpar o cache DNS.";
        });
        Reload();
    }

    // DEVMODEW, fixed-size Windows display fields.
    [StructLayout(LayoutKind.Explicit,Size=220)]
    struct DisplayMode
    {
        [FieldOffset(68)]public ushort Size;
        [FieldOffset(72)]public uint Fields;
        [FieldOffset(84)]public uint Orientation;
        [FieldOffset(168)]public uint Bits;
        [FieldOffset(172)]public uint Width;
        [FieldOffset(176)]public uint Height;
        [FieldOffset(180)]public uint Flags;
        [FieldOffset(184)]public uint Hz;
        public override string ToString()=>$"{Width} × {Height}   ·   {Hz} Hz";
    }
    [DllImport("user32.dll",EntryPoint="EnumDisplaySettingsW")]
    static extern bool EnumMode(IntPtr device,int index,ref DisplayMode mode);
    [DllImport("user32.dll",EntryPoint="ChangeDisplaySettingsW")]
    static extern int ChangeMode(ref DisplayMode mode,uint flags);
    static DisplayMode CurrentMode()
    {
        var mode=new DisplayMode{Size=220};
        if(!EnumMode(IntPtr.Zero,-1,ref mode))throw new InvalidOperationException("Monitor principal indisponível.");
        return mode;
    }
    void ScreenPanel(Panel panel)
    {
        var label=Add(panel,new TextBlock());
        var modes=Add(panel,new ComboBox());
        void LoadModes()
        {
            var current=CurrentMode();
            label.Text=$"Monitor principal · {current}";
            var options=new List<DisplayMode>{current};
            for(int i=0;;i++)
            {
                var m=new DisplayMode{Size=220};
                if(!EnumMode(IntPtr.Zero,i,ref m))break;
                if(m.Bits==current.Bits && m.Orientation==current.Orientation && (m.Flags&2)==0 && m.Hz>1)
                    options.Add(m);
            }
            modes.ItemsSource=options.DistinctBy(m=>(m.Width,m.Height,m.Hz)).OrderByDescending(m=>m.Width)
                .ThenByDescending(m=>m.Height).ThenByDescending(m=>m.Hz).ToArray();
            modes.SelectedItem=current;
        }
        LabelLine(panel,"Teste a resolução e a frequência. Sem confirmação, a tela volta ao ajuste anterior em 15 segundos.");
        var bar=Bar(panel);
        Local(bar,"Testar ajuste",()=>{
            var old=CurrentMode();
            var chosen=(DisplayMode)modes.SelectedItem;
            if((old.Width,old.Height,old.Hz)==(chosen.Width,chosen.Height,chosen.Hz))return "Esse ajuste já está ativo.";
            var next=old;
            next.Width=chosen.Width;next.Height=chosen.Height;next.Hz=chosen.Hz;
            next.Fields=old.Fields=0x00080000|0x00100000|0x00400000;
            if(ChangeMode(ref next,2)!=0)return "O Windows recusou essa combinação.";
            var prompt=new Window{Owner=this,Title="Manter ajuste de tela?",SizeToContent=SizeToContent.WidthAndHeight,
                WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,Topmost=true};
            var stack=new StackPanel{Margin=new Thickness(22)};
            prompt.Content=stack;
        Appearance.Frame(prompt);
            var text=Add(stack,new TextBlock{Text=$"{next} · Reverter em 15 s"});
            var buttons=Bar(stack);
            Add(buttons,new Button{Content="Reverter",IsCancel=true,IsDefault=true});
            Add(buttons,new Button{Content="Manter"}).Click+=(_,_)=>prompt.DialogResult=true;
            var clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            int remaining=15;
            clock.Tick+=(_,_)=>{if(--remaining==0)prompt.Close();else text.Text=$"{next} · Reverter em {remaining} s";};
            bool saved=false;
            if(ChangeMode(ref next,0)!=0)return "Não foi possível iniciar o teste.";
            try
            {
                clock.Start();
                if(prompt.ShowDialog()==true)saved=ChangeMode(ref next,1)==0;
            }
            finally
            {
                clock.Stop();
                if(!saved && ChangeMode(ref old,0)!=0)throw new InvalidOperationException("Falha ao restaurar. Confira a resolução no Windows.");
                LoadModes();
            }
            return saved?"Ajuste salvo.":"Ajuste anterior restaurado.";
        });
        Local(bar,"Atualizar",()=>{LoadModes();return "Modos atualizados.";});
        LoadModes();
    }
}
