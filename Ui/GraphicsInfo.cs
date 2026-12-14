using Core;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Ui;
static class GraphicsInfo
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Description {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;
        public uint Vendor,Device,SubSystem,Revision;
        public nuint Video,SystemMemory,Shared;
        public uint Low,High;
    }
    [DllImport("dxgi.dll")]static extern int CreateDXGIFactory(ref Guid iid,out IntPtr factory);
    [DllImport("dxcore.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int DXCoreCreateAdapterFactory(ref Guid iid,out nint factory);
    static unsafe string Kind(ulong luid){
        const string absent="tipo indisponível";
        Guid factoryId=new("78ee5945-c36e-4b13-a669-005dd11c0f06"),adapterId=new("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e");
        try{
            if(DXCoreCreateAdapterFactory(ref factoryId,out var factory)<0)return absent;
            try{
                // IDXCoreAdapterFactory.GetAdapterByLuid, IDXCoreAdapter.GetProperty(IsIntegrated)
                var get=(delegate* unmanaged[Stdcall]<nint,ulong*,Guid*,nint*,int>)(*(nint**)factory)[4];
                nint adapter=0;
                if(get(factory,&luid,&adapterId,&adapter)<0)return absent;
                try{
                    var read=(delegate* unmanaged[Stdcall]<nint,int,nuint,byte*,int>)(*(nint**)adapter)[6];
                    byte integrated=0;
                    return read(adapter,12,1,&integrated)<0?absent:integrated==1?"integrada":"dedicada";
                }finally{Marshal.Release(adapter);}
            }finally{Marshal.Release(factory);}
        }catch(Exception e)when(e is DllNotFoundException or EntryPointNotFoundException){return absent;}
    }
    public record Adapter(string Name,string Key,double Video,string Type){
        public override string ToString()=>$"{Name}    {Type}    {Video:F0} MiB de vídeo";
    }
    public static unsafe Adapter[] Adapters(){
        var result=new List<Adapter>();
        var iid=new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
        if(CreateDXGIFactory(ref iid,out var factory)<0)return [];
        try{
            // IDXGIFactory.EnumAdapters and IDXGIAdapter.GetDesc.
            var enumerate=(delegate* unmanaged[Stdcall]<nint,uint,nint*,int>)(*(nint**)factory)[7];
            byte* buffer=stackalloc byte[320];
            for(uint i=0;i<32;i++){
                nint adapter=0;
                if(enumerate(factory,i,&adapter)<0)break;
                try{
                    var describe=(delegate* unmanaged[Stdcall]<nint,byte*,int>)(*(nint**)adapter)[8];
                    if(describe(adapter,buffer)<0)continue;
                    var d=Marshal.PtrToStructure<Description>((nint)buffer);
                    if(d.Vendor!=0x1414)result.Add(new(d.Name,$"luid_0x{d.High:x8}_0x{d.Low:x8}",d.Video/1048576d,Kind(((ulong)d.High<<32)|d.Low)));
                }finally{Marshal.Release(adapter);}
            }
        }finally{Marshal.Release(factory);}
        return result.ToArray();
    }
    public static string Active(GameApp game){
        var category=new PerformanceCounterCategory("GPU Engine");
        Dictionary<string,CounterSample> Read()=>category.ReadCategory().Values.Cast<InstanceDataCollection>()
            .SelectMany(c=>c.Values.Cast<InstanceData>()).Where(v=>v.InstanceName.StartsWith($"pid_{game.Pid}_",StringComparison.OrdinalIgnoreCase)&&
                v.Sample.CounterType==PerformanceCounterType.Timer100Ns).DistinctBy(v=>v.InstanceName).ToDictionary(x=>x.InstanceName,x=>x.Sample);
        var first=Read();Thread.Sleep(750);
        var second=Read();
        if(!GameBoost.Running(game))return "Jogo encerrado.";
        var lines=new List<string>();
        foreach(var gpu in Adapters()){
            var peak=second.Where(x=>x.Key.Contains(gpu.Key,StringComparison.OrdinalIgnoreCase)&&first.ContainsKey(x.Key))
                .Select(x=>CounterSample.Calculate(first[x.Key],x.Value)).DefaultIfEmpty().Max();
            if(peak>0)lines.Add($"{gpu.Name}    motor mais ocupado {peak:F1}%");
        }
        return lines.Count==0?"Nenhuma atividade medida neste intervalo.":string.Join("\n",lines);
    }
    public static string Features(GameEntry game,CancellationToken token){
        var folder=game.FileOnly?Path.GetDirectoryName(game.Path)!:game.Path;
        if(folder.StartsWith(@"\\")||!Directory.Exists(folder)||Path.GetPathRoot(folder)==folder)return "Escolha uma pasta local do jogo.";
        Archives.Ordinary(folder);
        var found=new HashSet<string>();
        var options=new System.IO.EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=8,IgnoreInaccessible=true,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System};
        foreach(var path in Directory.EnumerateFiles(folder,"*.dll",options).Take(8000)){
            token.ThrowIfCancellationRequested();
            string name=Path.GetFileName(path).ToLowerInvariant();
            if(name=="nvngx_dlss.dll")found.Add("DLSS");
            if(name.Contains("ffx_fsr")||name.Contains("fidelityfx_fsr")||name.Contains("amd_fidelityfx_upscaler"))found.Add("FSR");
            if(name.StartsWith("libxess"))found.Add("XeSS");
        }
        return (found.Count==0?"Nenhuma biblioteca reconhecida.":"Bibliotecas encontradas    "+string.Join(", ",found))+
            "\nConfirme o suporte no jogo. Uma biblioteca pode estar desativada ou incorporada ao executável.";
    }
    public static string Preview(string path){
        if(!Path.GetFileName(path).Equals("GameUserSettings.ini",StringComparison.OrdinalIgnoreCase)||path.StartsWith(@"\\")||
            new FileInfo(path).Length>1048576)throw new InvalidDataException("Selecione GameUserSettings.ini local de até 1 MiB.");
        Archives.Ordinary(path);
        var values=File.ReadLines(path).Where(l=>Regex.IsMatch(l,@"^(ResolutionSize[XY]|FrameRateLimit|bUseVSync|FullscreenMode|sg\.[A-Za-z]+Quality)=[\d.TrueFals-]+$",RegexOptions.IgnoreCase)).Take(25).ToArray();
        if(values.Length==0)throw new InvalidDataException("Nenhum ajuste compatível.");
        var hints=new List<string>();
        if(values.Any(s=>Regex.IsMatch(s,@"^sg\.ShadowQuality=[34]$")))hints.Add("Sombras altas. Teste um nível abaixo no jogo.");
        if(values.Any(s=>Regex.IsMatch(s,@"^sg\.ResolutionQuality=1[1-9]\d")))hints.Add("Escala acima de 100%. Teste 100%.");
        return string.Join("\n",hints.Concat(values));
    }
}
public partial class MainWindow
{
    void GraphicsTools(Panel panel,Func<GameApp?> current,ComboBox list){
        var row=Bar(panel);
        var text=Add(panel,new TextBlock{TextWrapping=System.Windows.TextWrapping.Wrap});
        ButtonFor(row,"GPU em uso",async ()=>{
            if(current() is not GameApp game)return "Selecione um jogo aberto.";
            text.Text=await Task.Run(()=>GraphicsInfo.Active(game));
            return "Atividade gráfica do processo por adaptador.";
        });
        ButtonFor(row,"DLSS, FSR e XeSS",async ()=>{
            var game=Pick<GameEntry>(list);
            text.Text=await Task.Run(()=>GraphicsInfo.Features(game,stop.Token));
            return game.Title+" · verificação local concluída.";
        });
        Local(row,"Preferência de GPU",()=>{
            Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics"){UseShellExecute=true});
            return "Escolha o executável e a GPU preferida no Windows.";
        });
        Local(row,"Analisar e copiar configurações",()=>{
            var file=new OpenFileDialog{Filter="Unreal Engine|GameUserSettings.ini"};
            if(file.ShowDialog()!=true)return "Cancelado.";
            text.Text=GraphicsInfo.Preview(file.FileName);
            string copy=file.FileName+"."+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".bak";
            File.Copy(file.FileName,copy,false);
            text.Text+="\nCópia salva em "+copy;
            return "Ajustes originais preservados. Faça as alterações pelo menu do jogo.";
        });
    }
}
