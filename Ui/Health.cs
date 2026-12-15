using Core;
using System.IO;
using System.Management;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Ui;

public partial class MainWindow
{
    static string ProcessUsage()
    {
        static Dictionary<(int Id,long Start),(string Name,double Time,long Bytes)> ReadApps(){
            var samples=new Dictionary<(int,long),(string,double,long)>();
            foreach(var process in Process.GetProcesses()){
                using(process)try{
                    if(process.SessionId!=0)samples[(process.Id,process.StartTime.Ticks)]=(process.ProcessName,process.TotalProcessorTime.TotalSeconds,process.WorkingSet64);
                }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
            }
            return samples;
        }
        var first=ReadApps();
        var timer=Stopwatch.StartNew();
        Thread.Sleep(750);
        var second=ReadApps();
        var seconds=timer.Elapsed.TotalSeconds*Environment.ProcessorCount;
        var results=second.Where(x=>first.ContainsKey(x.Key)).GroupBy(x=>x.Value.Name)
            .Select(g=>new {Name=g.Key,Load=g.Sum(x=>x.Value.Time-first[x.Key].Time)*100/seconds,Ram=g.Sum(x=>x.Value.Bytes)/1048576d}).ToArray();
        return string.Join("\n",results.OrderByDescending(x=>x.Load).Take(5).Union(results.OrderByDescending(x=>x.Ram).Take(5))
            .Select(x=>$"{x.Name}    CPU {x.Load:F1}%    RAM {x.Ram:F0} MiB"));
    }
    static string HealthReport()
    {
        var lines=new List<string>{MemoryInfo.Read()?.ToString()??"Memória indisponível"};
        foreach(var drive in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed&&x.IsReady))
            lines.Add((drive.AvailableFreeSpace<10L*1073741824?"Pouco espaço livre    ":"")+$"{drive.Name}   {drive.AvailableFreeSpace/1073741824d:F1} GiB livres de {drive.TotalSize/1073741824d:F1} GiB");
        try{foreach(var adapter in GraphicsInfo.Adapters())lines.Add(adapter.ToString());}
        catch(Exception){lines.Add("Adaptadores de vídeo indisponíveis.");}
        lines.Add("Processador    "+Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",""));
        const string bios=@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";
        lines.Add($"Placa-mãe    {Registry.GetValue(bios,"BaseBoardManufacturer","")} {Registry.GetValue(bios,"BaseBoardProduct","")}");
        lines.Add($"BIOS    {Registry.GetValue(bios,"BIOSVendor","")} {Registry.GetValue(bios,"BIOSVersion","")} {Registry.GetValue(bios,"BIOSReleaseDate","")}");
        var source=new Sensors();
        var sensor=source.Read();
        lines.Insert(0,HealthSummary(sensor));
        if(source.CoreClocks.Length>0)lines.Add("Frequência por processador lógico (MHz)    "+string.Join("    ",source.CoreClocks));
        if(sensor.PowerCap.HasValue)lines.Add("Limite de potência da GPU    "+(sensor.PowerCap.Value?"Ativo":"Não atingido"));
        if(source.Fan.HasValue)lines.Add($"Ventoinha da GPU    {source.Fan:F0}%");
        if(sensor.CpuMHz.HasValue)lines.Add($"CPU    {sensor.CpuMHz:F0} MHz"+(sensor.CpuTemp.HasValue?$"    {sensor.CpuTemp:F0} °C":""));
        if(sensor.GpuTemp.HasValue)lines.Add($"GPU    {sensor.GpuTemp:F0} °C"+(sensor.GpuMHz.HasValue?$"    {sensor.GpuMHz:F0} MHz":""));
        void Query(string title,string scope,string query,Func<ManagementObject,string> describe)
        {
            try{
                using var search=new ManagementObjectSearcher(scope,query);
                search.Options.Timeout=TimeSpan.FromSeconds(5);
                using var rows=search.Get();
                var results=rows.Cast<ManagementObject>().Take(6).Select(describe).ToArray();
                lines.Add(title+"    "+(results.Length==0?"sem dados":string.Join("\n",results)));
            }catch(Exception){lines.Add(title+"    leitura indisponível");}
        }
        string modules=MemoryModules.Read();
        if(modules!="")lines.Add(modules);
        else Query("RAM",@"root\cimv2","SELECT DeviceLocator,Capacity,ConfiguredClockSpeed FROM Win32_PhysicalMemory",x=>
            $"{x["DeviceLocator"]}    {Convert.ToDouble(x["Capacity"])/1073741824:F1} GiB    {x["ConfiguredClockSpeed"]} MT/s");
        var power=System.Windows.Forms.SystemInformation.PowerStatus;
        if(power.BatteryLifePercent is >=0 and <=1)
            lines.Add($"Bateria    {power.BatteryLifePercent:P0}    "+(power.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?"Na tomada":"Em bateria")+
                (power.BatteryLifeRemaining>0?$"    Autonomia estimada {TimeSpan.FromSeconds(power.BatteryLifeRemaining):h\\:mm}":""));
        Query("Descarga da bateria",@"root\wmi","SELECT * FROM BatteryStatus",x=>
            x["Discharging"] is true&&x["DischargeRate"] is uint watts&&watts<uint.MaxValue?$"{watts/1000d:F1} W":"Sem leitura de descarga");
        Query("Paginação",@"root\cimv2","SELECT * FROM Win32_PageFileUsage",x=>$"{x["Name"]}    {x["CurrentUsage"]} de {x["AllocatedBaseSize"]} MiB");
        Query("Discos",@"root\Microsoft\Windows\Storage","SELECT * FROM MSFT_PhysicalDisk",x=>
            $"{x["FriendlyName"]}    "+(x["HealthStatus"]?.ToString() switch{"0"=>"Saudável","1"=>"Atenção","2"=>"Crítico",_=>"Sem avaliação"}));
        Query("Temperatura dos discos",@"root\Microsoft\Windows\Storage","SELECT DeviceId,Temperature,Wear FROM MSFT_StorageReliabilityCounter",x=>
            $"Disco {x["DeviceId"]}    "+(Convert.ToInt32(x["Temperature"])>0?$"{x["Temperature"]} °C":"Sem sensor")+
            (x["Wear"]!=null&&Convert.ToDouble(x["Wear"]) is >=0 and <=100?$"    Vida estimada restante {100-Convert.ToDouble(x["Wear"]):F0}%":""));
        Query("SMART",@"root\wmi","SELECT * FROM MSStorageDriver_FailurePredictStatus",x=>
            $"{x["InstanceName"]}    "+(x["PredictFailure"] is true?"Risco de falha informado":"Sem previsão de falha"));
        double design=0;
        Query("Capacidade original",@"root\wmi","SELECT * FROM BatteryStaticData",x=>{design=Convert.ToDouble(x["DesignedCapacity"]);return $"{design} mWh";});
        Query("Carga máxima",@"root\wmi","SELECT * FROM BatteryFullChargedCapacity",x=>{
            double full=Convert.ToDouble(x["FullChargedCapacity"]);
            return $"{full} mWh"+(design>0&&full>0?$"    Desgaste estimado {Math.Max(0,1-full/design):P0}":"");
        });
        try{
            using var log=new EventLog("System");
            int count=log.Entries.Count;var errors=Enumerable.Range(0,Math.Min(count,500)).Select(i=>log.Entries[count-1-i])
                .Where(e=>e.EntryType==EventLogEntryType.Error && e.TimeGenerated>DateTime.Now.AddDays(-7))
                .Take(6).Select(e=>$"{e.TimeGenerated:g}    {e.Source}    Evento {e.InstanceId&65535}").ToArray();
            lines.Add("Erros recentes do sistema\n"+(errors.Length==0?"Nenhum erro nas entradas consultadas.":string.Join("\n",errors)));
        }catch(Exception){lines.Add("Eventos do Windows indisponíveis.");}
        return string.Join("\n",lines);
    }
    record CacheFile(string Path,long Bytes,DateTime Modified);
    record CacheRoot(string Title,string Folder,string Mask,int Days,bool Recursive);
    static CacheFile[] InspectCache(CacheRoot root)=>ScanCache(root,default);
    static CacheFile[] ScanCache(CacheRoot root,CancellationToken token)
    {
        var list=new List<CacheFile>();
        if(!Directory.Exists(root.Folder))return [];
        Archives.Ordinary(root.Folder);
        var opts=new System.IO.EnumerationOptions{RecurseSubdirectories=root.Recursive,MaxRecursionDepth=6,IgnoreInaccessible=true,
            AttributesToSkip=FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.ReadOnly};
        foreach(var f in new DirectoryInfo(root.Folder).EnumerateFiles(root.Mask,opts).Take(50000)){token.ThrowIfCancellationRequested();
            try{
                if(f.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-root.Days))list.Add(new(f.FullName,f.Length,f.LastWriteTimeUtc));
            }catch(IOException){}
        }
        return list.ToArray();
    }
    static string CleanCache(CacheRoot root,CacheFile[] preview)
    {
        var valid=InspectCache(root).ToHashSet();
        long bytes=0;int done=0;
        foreach(var file in preview.Where(valid.Contains)){
            try{
                Archives.Ordinary(file.Path);
                var f=new FileInfo(file.Path);
                if(f.LastWriteTimeUtc!=file.Modified||f.Length!=file.Bytes)continue;
                f.Delete();bytes+=file.Bytes;done++;
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
        return $"{done} arquivos removidos ({bytes/1048576d:F1} MiB). {preview.Length-done} preservados.";
    }
    void HealthPage()
    {
        var p=Page("Saúde","Saúde do PC","Confira memória, discos, bateria e falhas recentes. Recursos sem suporte aparecem como indisponíveis.");
        var checks=Bar(p);
        var report=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap,LineHeight=23});
        ButtonFor(checks,"Verificar saúde",async ()=>{
            report.Text="Consultando o Windows…";
            report.Text=await Task.Run(HealthReport);
            return "Diagnóstico concluído sem alterar o sistema.";
        });
        ButtonFor(checks,"Gerar diagnóstico",async ()=>{
            if(current==null && !running)await Refresh(true);
            if(current is not Snapshot snapshot)return running?"Aguarde a leitura dos dispositivos.":Status.Text;
            var screen=$"Tela principal · {SystemParameters.PrimaryScreenWidth:N0} × {SystemParameters.PrimaryScreenHeight:N0} unidades lógicas";
            report.Text=screen+"\n"+await Task.Run(()=>Diagnostics.Report(snapshot));
            return "Diagnóstico concluído. Use Exportar relatório para salvar.";
        });
        Local(checks,"Exportar relatório",()=>{
            if(string.IsNullOrWhiteSpace(report.Text)||report.Text=="Consultando o Windows.")return "Verifique a saúde ou gere um diagnóstico primeiro.";
            var save=new SaveFileDialog{Filter="Texto|*.txt",FileName="Hardware-MTinoco01.txt"};
            if(save.ShowDialog()!=true)return "Cancelado.";
            File.WriteAllText(save.FileName,"MTinoco01    "+DateTime.Now.ToString("g")+"\n"+report.Text);
            return "Relatório salvo.";
        });
        var apps=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap,LineHeight=22});
        ButtonFor(checks,"Ver consumo por aplicativo",async ()=>{
            apps.Text="Medindo CPU e memória.";
            apps.Text=await Task.Run(ProcessUsage);
            return "Maiores consumos de CPU e memória residente por aplicativo. Processos inacessíveis foram omitidos.";
        });
        Add(p,new TextBlock{Text="Limpeza de disco",FontSize=21,FontWeight=FontWeights.SemiBold});
        LabelLine(p,"Escolha uma categoria e confira a prévia. Feche o aplicativo antes da limpeza. Os shaders serão recriados e podem causar travamentos temporários.");
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots=new List<CacheRoot>{new("Temporários .tmp com mais de 7 dias",Path.Combine(local,"Temp"),"*.tmp",7,false)};
        void Cache(string name,string relative,int days=2){
            var path=Path.GetFullPath(Path.Combine(local,relative));
            if(Directory.Exists(path))roots.Add(new(name,path,"*",days,true));
        }
        Cache("Chrome · cache padrão",@"Google\Chrome\User Data\Default\Cache\Cache_Data");
        Cache("Edge · cache padrão",@"Microsoft\Edge\User Data\Default\Cache\Cache_Data");
        Cache("Steam · cache web",@"Steam\htmlcache\Cache\Cache_Data");
        Cache("Epic Games · cache web",@"EpicGamesLauncher\Saved\webcache\Cache\Cache_Data");
        Cache("Discord · cache web",@"..\Roaming\discord\Cache\Cache_Data");
        Cache("DirectX · shaders","D3DSCache",0);
        Cache("NVIDIA · shaders",@"NVIDIA\DXCache",0);
        StorageReview(p,roots);
        var category=Add(p,new ComboBox{ItemsSource=roots,DisplayMemberPath="Title",SelectedIndex=0});
        var info=Add(p,new TextBlock{TextWrapping=TextWrapping.Wrap});
        var files=Add(p,new ListBox{MaxHeight=165});
        var buttons=Bar(p);
        CacheFile[] preview=[];
        void Clear(){preview=[];info.Text="";files.ItemsSource=null;}
        category.SelectionChanged+=(_,_)=>Clear();
        ButtonFor(buttons,"Calcular espaço",async ()=>{
            Clear();
            var root=Pick<CacheRoot>(category);
            var found=await Task.Run(()=>InspectCache(root));
            if(!ReferenceEquals(category.SelectedItem,root))return "Categoria alterada. Calcule novamente.";
            preview=found;
            info.Text=$"{found.Length} arquivos    {found.Sum(f=>f.Bytes)/1048576d:F1} MiB estimados";
            files.ItemsSource=found.OrderByDescending(f=>f.Bytes).Select(f=>$"{f.Bytes/1048576d:F2} MiB    {f.Path}").ToArray();
            return "Prévia pronta. Nenhum arquivo removido.";
        });
        ButtonFor(buttons,"Limpar categoria",async ()=>{
            var root=Pick<CacheRoot>(category);
            var snapshot=preview;
            if(snapshot.Length==0)return "Primeiro calcule o espaço da categoria.";
            if(GameBoost.Pending)return "Restaure a sessão antes de limpar caches.";
            if(!Ask($"Excluir permanentemente os {snapshot.Length} arquivos da prévia de {root.Title}?"))return "Cancelado.";
            Clear();
            return await Task.Run(()=>CleanCache(root,snapshot));
        });
        ButtonFor(buttons,"Grandes arquivos em Downloads",async ()=>{
            Clear();
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
            var large=await Task.Run(()=>InspectCache(new("Downloads",path,"*",0,true)).Where(x=>x.Bytes>=104857600)
                .OrderByDescending(x=>x.Bytes).Take(40).Select(x=>$"{x.Bytes/1048576d:F0} MiB    {x.Path}").ToArray());
            files.ItemsSource=large;info.Text="Somente consulta · arquivos a partir de 100 MiB";
            return "Downloads e instaladores pessoais não são excluídos pelo programa.";
        });
    }
}
