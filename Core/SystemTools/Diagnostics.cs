using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Reflection.PortableExecutable;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Core;

public static class Diagnostics
{
    public static string Report(Snapshot scan)
    {
        var text=new StringBuilder();
        foreach(var (label,classes) in new (string,string[])[]{
            ("Áudio",["MEDIA","AudioEndpoint"]),("Rede",["Net"]),("Vídeo e monitores",["Display","Monitor"])})
        {
            text.AppendLine(label);
            foreach(var d in scan.Devices.Where(d=>d.Presence==Presence.Present && classes.Contains(d.ClassName,StringComparer.OrdinalIgnoreCase)))
                text.AppendLine($"  {d.Name} · {d.Diagnosis} · {d.DriverVersion??"versão indisponível"}");
        }
        text.AppendLine("\nInterfaces de rede");
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType!=NetworkInterfaceType.Loopback))
        {
            var ip=nic.GetIPProperties();
            text.AppendLine($"  {nic.Name} · {nic.OperationalStatus} · {ip.UnicastAddresses.Count} endereços · {ip.GatewayAddresses.Count} gateways · {ip.DnsAddresses.Count} servidores DNS");
        }
        text.AppendLine("\nRuntimes registrados");
        foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
        {
            using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
            foreach(var arch in new[]{"x86","x64","arm64"})
            {
                using var vc=machine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\"+arch);
                if(vc?.GetValue("Installed") is 1) text.AppendLine($"  Visual C++ {arch} · {vc.GetValue("Version")}");
                using var dot=machine.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\"+arch+@"\sharedfx");
                if(dot==null) continue;
                foreach(var name in dot.GetSubKeyNames())
                {
                    using var fx=dot.OpenSubKey(name);
                    text.AppendLine($"  {name} {arch} · {string.Join(", ",fx?.GetValueNames()??[])}");
                }
            }
        }
        return text.ToString();
    }
    // Lê diretórios PE de importação normal e tardia sem carregar DLLs do jogo.
    public static string Inspect(string path)
    {
        using var file=File.OpenRead(path);
        using var pe=new PEReader(file);
        var headers=pe.PEHeaders;
        var h=headers.PEHeader??throw new BadImageFormatException();
        string arch=headers.CoffHeader.Machine switch {Machine.I386=>"x86",Machine.Amd64=>"x64",Machine.Arm64=>"arm64",_=>"outra"};
        string win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string system=Path.Combine(win,arch=="x86"?"SysWOW64":"System32");
        var output=new StringBuilder($"Arquitetura do aplicativo · {arch}\nA busca local cobre a pasta do aplicativo e a pasta de sistema. API sets, WinSxS e carregamento dinâmico podem resolver outros nomes.\n");
        void Read(DirectoryEntry dir,bool delay)
        {
            if(dir.RelativeVirtualAddress==0) return;
            int size=delay?32:20;
            if(dir.Size<size || dir.Size>size*8192) throw new BadImageFormatException();
            var bytes=pe.GetSectionData(dir.RelativeVirtualAddress).GetContent(0,dir.Size).ToArray();
            for(int i=0;i+size<=bytes.Length;i+=size)
            {
                var row=bytes.AsSpan(i,size);
                if(row.IndexOfAnyExcept((byte)0)<0) break;
                uint address=BinaryPrimitives.ReadUInt32LittleEndian(row[(delay?4:12)..]);
                int rva=delay && (row[0]&1)==0?checked((int)(address-h.ImageBase)):checked((int)address);
                var data=pe.GetSectionData(rva);
                var b=data.GetContent(0,Math.Min(data.Length,260)).ToArray();
                int end=Array.IndexOf(b,(byte)0);
                if(end<1) throw new BadImageFormatException();
                string name=Encoding.ASCII.GetString(b,0,end);
                if(name!=Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0) throw new BadImageFormatException();
                bool found=File.Exists(Path.Combine(Path.GetDirectoryName(path)!,name)) || File.Exists(Path.Combine(system,name));
                string family=name.ToLowerInvariant() switch {
                    var n when n.StartsWith("vcruntime") || n.StartsWith("msvcp")=>" · Visual C++",
                    var n when n.StartsWith("d3dx") || n.StartsWith("xinput1_3") || n.StartsWith("xaudio2_7")=>" · DirectX legado",
                    "mscoree.dll"=>" · .NET Framework",_=>""};
                output.AppendLine($"{name} · {(delay?"tardia":"direta")} · {(found?"arquivo localizado":"não localizado nas pastas consultadas")}{family}");
            }
        }
        Read(h.ImportTableDirectory,false);Read(h.DelayImportTableDirectory,true);
        return output.ToString();
    }
}
public record GameApp(int Pid,long Started,string Name)
{
    public override string ToString()=>$"{Name} · PID {Pid}";
}
public static class GameBoost
{
    record Undo(GameApp App,ProcessPriorityClass Before,ProcessPriorityClass? Applied=null);
    static string FileName=>Path.Combine(Storage.UserRoot,"boost.json");
    public static bool Pending=>File.Exists(FileName);
    public static GameApp[] Apps()
    {
        int session=CurrentSession;
        var apps=new List<GameApp>();
        foreach(var p in Process.GetProcesses()) using(p)
        try
        {
            if(p.Id!=Environment.ProcessId && p.SessionId==session && p.MainWindowHandle!=0 &&
                p.PriorityClass==ProcessPriorityClass.Normal && !p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase))
                apps.Add(new(p.Id,p.StartTime.ToUniversalTime().Ticks,p.ProcessName));
        }
        catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
        return apps.OrderBy(a=>a.Name).ToArray();
    }
    static int CurrentSession {get{using var self=Process.GetCurrentProcess();return self.SessionId;}}
    static bool Same(Process p,GameApp app)=>p.SessionId==CurrentSession &&
        p.StartTime.ToUniversalTime().Ticks==app.Started && p.ProcessName==app.Name;
    record Session(Undo[] Changes, Guid? OriginalPlan,Guid? AppliedPlan=null,int? Toast=null,int? Owner=null,long? Started=null,Guid? Transition=null);
    static readonly Guid Saver=new("a1841308-3541-4fab-bc81-f71556f20b4a");
    const string Notifications=@"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    static int ToastValue()
    {
        using var key=Registry.CurrentUser.OpenSubKey(Notifications);
        return key?.GetValue("ToastEnabled") is int value?value:-1;
    }
    static void Toast(int value)
    {
        using var key=Registry.CurrentUser.CreateSubKey(Notifications);
        if(value==-1)key.DeleteValue("ToastEnabled",false);
        else key.SetValue("ToastEnabled",value,RegistryValueKind.DWord);
    }
    static void VerifyOwner(Session session)
    {
        if(session.Owner is not int id || id==Environment.ProcessId)return;
        try{
            using var process=Process.GetProcessById(id);
            if(!process.HasExited && process.StartTime.ToUniversalTime().Ticks==session.Started)
                throw new InvalidOperationException("A sessão pertence a outra janela aberta.");
        }catch(ArgumentException){}
    }
    static readonly Guid Performance=new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    [System.Runtime.InteropServices.DllImport("powrprof.dll")]
    static extern int PowerGetActiveScheme(IntPtr root,out IntPtr ptr);
    [System.Runtime.InteropServices.DllImport("powrprof.dll")]
    static extern int PowerSetActiveScheme(IntPtr root,ref Guid plan);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr ptr);
    static Guid Plan()
    {
        int code=PowerGetActiveScheme(IntPtr.Zero,out var ptr);
        if(code!=0)throw new System.ComponentModel.Win32Exception(code);
        try{return System.Runtime.InteropServices.Marshal.PtrToStructure<Guid>(ptr);}
        finally{LocalFree(ptr);}
    }
    static void SetPlan(Guid plan)
    {
        int code=PowerSetActiveScheme(IntPtr.Zero,ref plan);
        if(code!=0 || Plan()!=plan)throw new InvalidOperationException("Plano indisponível. Tente sem alterar a energia.");
    }
    public static bool Running(GameApp app)
    {
        try {using var p=Process.GetProcessById(app.Pid);return !p.HasExited && Same(p,app);}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException){return false;}
    }
    public static void Begin(GameApp? game,IEnumerable<GameApp> background,bool power,bool saver=false,bool quiet=false,bool observe=false)
    {
        var changes=background.Distinct().Select(a=>new Undo(a,ProcessPriorityClass.Normal,ProcessPriorityClass.BelowNormal)).ToList();
        if(game!=null)changes.Add(new(game,ProcessPriorityClass.Normal,ProcessPriorityClass.AboveNormal));
        if((!power && !saver && !quiet && !observe && changes.Count==0) || changes.Select(c=>c.App.Pid).Distinct().Count()!=changes.Count)
            throw new InvalidOperationException("Selecione aplicativos diferentes do jogo.");
        var available=Apps().ToHashSet();
        if(Pending || changes.Any(c=>!available.Contains(c.App)))throw new InvalidOperationException("Atualize a lista ou restaure a sessão anterior.");
        Guid applied=saver?Saver:Performance;
        Guid? original=power||saver?Plan():null;
        if(original==applied)original=null;
        int? toast=quiet?ToastValue():null;
        using var owner=Process.GetCurrentProcess();
        Directory.CreateDirectory(Storage.UserRoot);
        Save(new Session(changes.ToArray(),original,applied,toast,owner.Id,owner.StartTime.ToUniversalTime().Ticks),false);
        try
        {
            foreach(var c in changes)
            {
                using var p=Process.GetProcessById(c.App.Pid);
                if(!Same(p,c.App)||p.PriorityClass!=c.Before)throw new InvalidOperationException("Processo alterado.");
                p.PriorityClass=c.Applied!.Value;
            }
            if(original!=null)SetPlan(applied);
            if(quiet)Toast(0);
        }
        catch {End();throw;}
    }
    static void Save(Session session,bool replace)
    {
        var temp=FileName+"."+Guid.NewGuid()+".tmp";
        try
        {
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {JsonSerializer.Serialize(f,session);f.Flush(true);}
            File.Move(temp,FileName,replace);
        }
        finally{File.Delete(temp);}
    }
    static readonly Guid Balanced=new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static void Cooling(bool reduce)
    {
        var s=JsonSerializer.Deserialize<Session>(File.ReadAllBytes(FileName))??throw new InvalidDataException();
        VerifyOwner(s);
        Guid expected=reduce?Performance:Balanced,next=reduce?Balanced:Performance;
        if(s.Owner!=Environment.ProcessId||s.OriginalPlan==null||s.AppliedPlan!=expected||Plan()!=expected)
            throw new InvalidOperationException("Plano alterado externamente. Controle térmico pausado.");
        Save(s with{Transition=next},true);
        SetPlan(next);
        Save(s with{AppliedPlan=next,Transition=null},true);
    }
    public static bool RecoverAbandoned()
    {
        if(!Pending)return false;
        var session=JsonSerializer.Deserialize<Session>(File.ReadAllBytes(FileName));
        if(session?.Owner is not int id||session.Started==null||session.Owner==Environment.ProcessId)return false;
        try{
            using var owner=Process.GetProcessById(id);
            if(!owner.HasExited&&owner.StartTime.ToUniversalTime().Ticks==session.Started)return false;
        }catch(ArgumentException){}
        End();return true;
    }
    public static void AdjustBackground(GameApp[] apps,bool lower)
    {
        var session=JsonSerializer.Deserialize<Session>(File.ReadAllBytes(FileName))??throw new InvalidDataException();
        VerifyOwner(session);
        if(session.Owner!=Environment.ProcessId)throw new InvalidOperationException("Sessão não reconhecida.");
        var eligible=lower?Apps().ToHashSet():[];
        var changes=session.Changes.ToList();
        foreach(var app in apps.Distinct()){
            if(!Running(app))continue;
            using var p=Process.GetProcessById(app.Pid);
            if(!Same(p,app))continue;
            if(lower){
                if(!eligible.Contains(app)||changes.Any(c=>c.App==app)||p.PriorityClass!=ProcessPriorityClass.Normal)continue;
                changes.Add(new(app,ProcessPriorityClass.Normal,ProcessPriorityClass.BelowNormal));
                Save(session with {Changes=changes.ToArray()},true);
                p.PriorityClass=ProcessPriorityClass.BelowNormal;
            }else{
                var undo=changes.Find(c=>c.App==app && c.Applied==ProcessPriorityClass.BelowNormal);
                if(undo==null)continue;
                if(p.PriorityClass==undo.Applied)p.PriorityClass=undo.Before;
                changes.Remove(undo);
                Save(session with {Changes=changes.ToArray()},true);
            }
        }
    }
    public static void AttachGame(GameApp game)
    {
        var session=JsonSerializer.Deserialize<Session>(File.ReadAllBytes(FileName))??throw new InvalidDataException();
        VerifyOwner(session);
        if(session.Changes.Any(c=>c.App.Pid==game.Pid || c.Applied!=ProcessPriorityClass.BelowNormal) || !Apps().Contains(game))
            throw new InvalidOperationException("Atualize a seleção do jogo.");
        using var p=Process.GetProcessById(game.Pid);
        if(!Same(p,game)||p.PriorityClass!=ProcessPriorityClass.Normal)throw new InvalidOperationException("Processo alterado.");
        Save(session with {Changes=[..session.Changes,new Undo(game,ProcessPriorityClass.Normal,ProcessPriorityClass.AboveNormal)]},true);
        p.PriorityClass=ProcessPriorityClass.AboveNormal;
    }
    public static void End()
    {
        if(!Pending)return;
        using var doc=JsonDocument.Parse(File.ReadAllBytes(FileName));
        var root=doc.RootElement;
        Session session=root.TryGetProperty("Changes",out _)
            ?root.Deserialize<Session>()??throw new InvalidDataException()
            :new([root.Deserialize<Undo>()??throw new InvalidDataException()],null);
        VerifyOwner(session);
        var errors=new List<Exception>();
        foreach(var c in session.Changes)
        {
            var applied=c.Applied??ProcessPriorityClass.BelowNormal;
            if(applied is not (ProcessPriorityClass.AboveNormal or ProcessPriorityClass.BelowNormal)||c.Before!=ProcessPriorityClass.Normal)
                throw new InvalidDataException();
            try
            {
                using var p=Process.GetProcessById(c.App.Pid);
                if(Same(p,c.App)&&p.PriorityClass==applied)p.PriorityClass=c.Before;
            }
            catch(ArgumentException){}
            catch(Exception e){errors.Add(e);}
        }
        try{if(session.Toast is -1 or 1 && ToastValue()==0)Toast(session.Toast.Value);}
        catch(Exception e){errors.Add(e);}
        try{if(session.OriginalPlan is Guid plan && (Plan()==(session.AppliedPlan??Performance)||session.Transition is Guid transition&&Plan()==transition))SetPlan(plan);}
        catch(Exception e){errors.Add(e);}
        if(errors.Count>0)throw new AggregateException("Restauração incompleta. Tente novamente.",errors);
        File.Delete(FileName);
    }
}
