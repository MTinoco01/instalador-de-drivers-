using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Ui;
public partial class MainWindow
{
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessions {
        void GetAudioSessionControl(ref Guid session,uint flags,out IntPtr control);
        void GetSimpleAudioVolume(ref Guid session,uint flags,out IntPtr volume);
        void GetSessionEnumerator(out ISessionList list);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionList {
        void GetCount(out int count);
        void GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)] out object session);
    }
    [ComImport,Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionInfo {
        void GetState(out int state);
        void GetDisplayName(out IntPtr text);
        void SetDisplayName(IntPtr text,IntPtr context);
        void GetIconPath(out IntPtr text);
        void SetIconPath(IntPtr text,IntPtr context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group,IntPtr context);
        void RegisterAudioSessionNotification(IntPtr callback);
        void UnregisterAudioSessionNotification(IntPtr callback);
        void GetSessionIdentifier(out IntPtr text);
        void GetSessionInstanceIdentifier(out IntPtr text);
        void GetProcessId(out uint pid);
    }
    [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAppLevel {
        void SetMasterVolume(float level,IntPtr context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)]bool value,IntPtr context);
        void GetMute([MarshalAs(UnmanagedType.Bool)]out bool value);
    }
    sealed class OverlayMixer:IDisposable
    {
        readonly List<object> refs=[];
        Action? refresh;
        public void Refresh(){try{refresh?.Invoke();}catch(COMException){refresh=null;}}
        T Hold<T>(T value) where T:class{refs.Add(value);return value;}
        public void Dispose(){
            for(int i=refs.Count-1;i>=0;i--)Marshal.ReleaseComObject(refs[i]);
            refs.Clear();refresh=null;
        }
        public void Load(StackPanel panel,Action<string> mini){
            panel.Children.Clear();Dispose();
            var labels=new List<string>();
            void Row(string name,float level,bool silent,Action<float> volume,Action<bool> mute){
                var bar=new DockPanel{Margin=new Thickness(0,3,0,2)};
                var label=new TextBlock{VerticalAlignment=VerticalAlignment.Center};
                var button=new Button{Padding=new Thickness(5,3,5,3),Margin=new Thickness(0,0,8,0),FontFamily=new("Segoe MDL2 Assets"),ToolTip="Silenciar ou reativar "+name};
                DockPanel.SetDock(label,Dock.Right);bar.Children.Add(label);bar.Children.Add(button);
                bar.Children.Add(new TextBlock{Text=name,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center});
                var range=new Slider{Minimum=0,Maximum=100,Value=level*100,IsMoveToPointEnabled=true,Margin=new Thickness(0,3,0,8)};
                System.Windows.Automation.AutomationProperties.SetName(range,name);
                var index=labels.Count;labels.Add("");
                void Render(){
                    button.Content=silent?"\uE74F":"\uE767";
                    label.Text=silent?"Mudo":$"{range.Value:F0}%";
                    labels[index]=name+" "+label.Text;
                    mini(string.Join("   ·   ",labels.Take(2)));
                }
                void Failed(){label.Text="Atualize";button.IsEnabled=range.IsEnabled=false;}
                range.ValueChanged+=(_,_)=>{
                    try{volume((float)(range.Value/100));Render();}catch(COMException){Failed();}
                };
                button.Click+=(_,_)=>{
                    try{mute(!silent);silent=!silent;Render();}catch(COMException){Failed();}
                };
                panel.Children.Add(bar);panel.Children.Add(range);Render();
            }
            try{
                var type=Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"),true)!;
                var devices=Hold((IDeviceEnumerator)Activator.CreateInstance(type)!);
                devices.GetDefaultAudioEndpoint(0,1,out var device);Hold(device);
                var id=typeof(IVolume).GUID;
                device.Activate(ref id,23,IntPtr.Zero,out var obj);
                var master=(IVolume)Hold(obj);
                master.GetMasterVolumeLevelScalar(out var level);master.GetMute(out var mute);
                Row("Saída padrão",level,mute,v=>master.SetMasterVolumeLevelScalar(v,IntPtr.Zero),v=>master.SetMute(v,IntPtr.Zero));
                refresh=()=>{
                    master.GetMasterVolumeLevelScalar(out var current);master.GetMute(out var muted);
                    mini(muted?"Saída sem som":$"Volume    {current*100:F0}%");
                };
                id=typeof(IAudioSessions).GUID;
                device.Activate(ref id,23,IntPtr.Zero,out var manager);
                ((IAudioSessions)Hold(manager)).GetSessionEnumerator(out var list);
                Hold(list).GetCount(out int count);
                for(int i=0;i<count;i++){
                    try{
                        list.GetSession(i,out var entry);
                        var session=(ISessionInfo)Hold(entry);
                        session.GetState(out var state);
                        if(state==2)continue;
                        session.GetProcessId(out var pid);
                        var app=(IAppLevel)entry;
                        app.GetMasterVolume(out var value);app.GetMute(out var silent);
                        string name="Sons do sistema";
                        if(pid!=0){using var p=Process.GetProcessById((int)pid);name=p.ProcessName;}
                        Row(name,value,silent,v=>app.SetMasterVolume(v,IntPtr.Zero),v=>app.SetMute(v,IntPtr.Zero));
                    }catch(Exception e)when(e is COMException or ArgumentException or InvalidCastException or InvalidOperationException or System.ComponentModel.Win32Exception){}
                }
            }catch(Exception e)when(e is COMException or InvalidCastException){
                LabelLine(panel,"Mixer indisponível. Verifique a saída de áudio.");
                if(labels.Count==0)mini("Áudio indisponível");
            }
        }
    }
}
