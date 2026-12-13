using Microsoft.Win32;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Core;

public record VendorRelease(string Component,string Version,string Date,string? Zip=null,string? Details=null);
public record VendorSource(string Vendor,string Product,string Portal,string Kind,Device[] Devices);
public record VendorResult(VendorSource Source,VendorRelease[] Rows,string Status,bool Failed=false);

public static class VendorCatalog
{
    const string Acer="https://www.acer.com/us-en/support/product-support/Nitro%20AN515-43/";
    const string Amd="https://www.amd.com/pt/support/downloads/drivers.html/processors/ryzen/ryzen-3000-series/amd-ryzen-7-3750h.html";
    const string Nvidia="https://www.nvidia.com/pt-br/drivers/";
    static readonly (string Brand,string Ids,string Url)[] Components=[
        ("Intel","8086|8087","https://www.intel.com/content/www/us/en/download-center/home.html"),
        ("Realtek","10EC|0BDA","https://www.realtek.com/Download/Index?lang=en"),
        ("MediaTek","14C3|0E8D","https://www.mediatek.com/"),
        ("Qualcomm","168C|17CB|0CF3|1969","https://www.qualcomm.com/support/product-support")];
    static readonly (string Brand,string Pattern,string Url)[] Manufacturers=[
        ("Acer","ACER","https://www.acer.com/br-pt/support/drivers-and-manuals"),
        ("ASUS","ASUS","https://www.asus.com/support/download-center/"),
        ("Dell","DELL","https://www.dell.com/support/home/en-us?app=drivers"),
        ("Lenovo","LENOVO","https://support.lenovo.com/us/en/"),
        ("HP","HP|HEWLETT","https://support.hp.com/us-en/drivers")];

    public static VendorSource[] Plan(Device[] devices,Host host)
    {
        using var bios=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        using var cpu=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return Plan(devices,host,bios?.GetValue("SystemManufacturer") as string??"",
            bios?.GetValue("SystemProductName") as string??"",cpu?.GetValue("ProcessorNameString") as string??"");
    }
    internal static VendorSource[] Plan(Device[] devices,Host host,string maker,string model,string cpu)
    {
        var present=devices.Where(d=>d.Presence==Presence.Present).DistinctBy(d=>d.InstanceId,StringComparer.OrdinalIgnoreCase).ToArray();
        Device[] ById(string ids)=>present.Where(d=>d.HardwareIds.Any(h=>Regex.IsMatch(h,
            @"^(?:PCI\\VEN_|USB\\VID_|HDAUDIO\\FUNC_\w+&VEN_)(?:"+ids+@")(?:&|$)",RegexOptions.IgnoreCase))).ToArray();
        var sources=new List<VendorSource>();
        bool x64=host.Architecture=="x64" && Version.TryParse(host.Version,out var os) && os.Major==10;
        foreach(var (brand,pattern,url) in Manufacturers.Where(x=>Regex.IsMatch(maker,x.Pattern,RegexOptions.IgnoreCase)))
        {
            bool nitro=x64 && brand=="Acer" && model.Trim().Equals("Nitro AN515-43",StringComparison.OrdinalIgnoreCase);
            sources.Add(new(brand,model,nitro?Acer:url,nitro?"acer":"manual",present));
        }
        var amd=ById("1002|1022");
        if(amd.Length>0){
            bool mobile=x64 && cpu.Contains("Ryzen 7 3750H",StringComparison.OrdinalIgnoreCase);
            sources.Add(new("AMD",mobile?"Ryzen 7 3750H":"AMD",mobile?Amd:"https://www.amd.com/pt/support/download/drivers.html",
                mobile?"amd":"manual",amd));
        }
        foreach(var gpu in ById("10DE").Where(d=>d.ClassName?.Equals("Display",StringComparison.OrdinalIgnoreCase)==true)
            .DistinctBy(d=>d.Name,StringComparer.OrdinalIgnoreCase)){
            var name=Regex.Replace(gpu.Name,"^NVIDIA ","",RegexOptions.IgnoreCase).Trim();
            sources.Add(new("NVIDIA",name,Nvidia,x64 && name.StartsWith("GeForce ",StringComparison.OrdinalIgnoreCase)?"nv":"manual",[gpu]));
        }
        foreach(var (brand,ids,url) in Components){
            var matches=ById(ids);
            if(matches.Length>0)sources.Add(new(brand,matches[0].Name,url,"manual",matches));
        }
        return sources.ToArray();
    }

    static readonly HttpClient Client=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,
        AutomaticDecompression=DecompressionMethods.All,CheckCertificateRevocationList=true}){Timeout=TimeSpan.FromSeconds(12)};
    static async Task<string> Get(string url,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("MTinoco01-DriverCatalog/1.0");
        using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(8*1024*1024,ct).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    public static async Task<ImportReport> ImportAcer(string url,CancellationToken ct)
    {
        if(!AcerZip(url))throw new InvalidDataException("Origem do ZIP inválida.");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(10));
        using var response=await Client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,limit.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength>Archives.MaxBytes)throw new InvalidDataException("ZIP acima do limite.");
        string dir=Path.Combine(Storage.UserRoot,"Downloads");
        Directory.CreateDirectory(dir);
        Archives.Ordinary(dir);
        string file=Path.Combine(dir,Guid.NewGuid()+".zip");
        try{
            await using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)){
                await using var input=await response.Content.ReadAsStreamAsync(limit.Token);
                byte[] buffer=new byte[81920];
                int n;
                while((n=await input.ReadAsync(buffer,limit.Token))>0){
                    if(output.Position+n>Archives.MaxBytes)throw new InvalidDataException("ZIP acima do limite.");
                    await output.WriteAsync(buffer.AsMemory(0,n),limit.Token);
                }
            }
            return await Task.Run(()=>IsolatedImport.Archive(file,url),limit.Token);
        }
        finally{File.Delete(file);}
    }
    static string Plain(string html)=>Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html,"<[^>]*>"," ")),@"\s+"," ").Trim();
    public static bool AcerZip(string? url)=>Uri.TryCreate(url,UriKind.Absolute,out var u) &&
        u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" && u.Fragment=="" &&
        u.IdnHost=="global-download.acer.com" && u.AbsolutePath.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
    internal static IEnumerable<VendorRelease> AcerRows(string html)
    {
        foreach(Match row in Regex.Matches(html,@"(?is)<tr\b[^>]*>(.*?)</tr>",RegexOptions.None,TimeSpan.FromSeconds(2))){
            var fields=Regex.Matches(row.Value,@"(?is)<td\b[^>]*>(.*?)</td>").Select(x=>Plain(x.Groups[1].Value)).ToArray();
            if(fields.Length<6 || !fields[1].Contains("Driver",StringComparison.OrdinalIgnoreCase) ||
                !Version.TryParse(fields[4],out _) || !DateOnly.TryParseExact(fields[3],"yyyy/MM/dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))continue;
            var link=WebUtility.HtmlDecode(Regex.Match(row.Value,"(?i)href\\s*=\\s*['\"]([^'\"]+)").Groups[1].Value);
            yield return new($"{fields[0]} · {fields[2]}",fields[4],date.ToString("yyyy-MM-dd"),AcerZip(link)?link:null);
        }
    }
    internal static IEnumerable<VendorRelease> AmdRows(string html,int windows)
    {
        string page=Plain(html);
        foreach(Match section in Regex.Matches(page,@"(?i)Windows (10|11)\b(.{0,15000}?)(?=Windows (?:10|11)\b|$)")){
            if(section.Groups[1].Value!=windows.ToString())continue;
            var m=Regex.Match(section.Value,@"(?i)Adrenalin\s+(\d+\.\d+\.\d+).{0,300}?(\d{4}-\d{2}-\d{2})");
            if(m.Success)yield return new("Adrenalin · Windows "+windows,m.Groups[1].Value,m.Groups[2].Value);
        }
    }
    internal static IEnumerable<VendorRelease> NvidiaRows(string json)
    {
        using var doc=JsonDocument.Parse(json);
        foreach(var item in doc.RootElement.GetProperty("IDS").EnumerateArray()){
            var info=item.GetProperty("downloadInfo");
            string Field(string key)=>info.TryGetProperty(key,out var value)?value.ToString():"";
            if(Field("IsBeta")!="0" || Field("IsActive")=="0" || !Version.TryParse(Field("Version"),out _) ||
                !int.TryParse(Field("ID"),out int id) || id<=0)continue;
            yield return new(Uri.UnescapeDataString(Field("Name")),Field("Version"),Field("ReleaseDateTime"),null,
                $"https://www.nvidia.com/en-us/drivers/details/{id}/");
        }
    }
    static async Task<VendorRelease[]> Fetch(VendorSource source,int windows,Func<string,CancellationToken,Task<string>> get,CancellationToken ct)
    {
        IEnumerable<VendorRelease> rows;
        if(source.Kind=="acer")rows=AcerRows(await get(Acer,ct));
        else if(source.Kind=="amd")rows=AmdRows(await get(Amd,ct),windows);
        else{
            string xml=await get("https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3",ct);
            var ids=XDocument.Parse(xml).Descendants("LookupValue").Where(x=>string.Equals((string?)x.Element("Name"),
                source.Product,StringComparison.OrdinalIgnoreCase)).Select(x=>(string?)x.Element("Value"))
                .Where(x=>int.TryParse(x,out _)).Distinct().Take(2).ToArray();
            if(ids.Length!=1)throw new InvalidDataException("Modelo ausente ou ambíguo no catálogo NVIDIA.");
            string url="https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?dch=1&func=DriverManualLookup&osID="+
                (windows==11?135:57)+"&pfid="+int.Parse(ids[0]!,CultureInfo.InvariantCulture);
            rows=NvidiaRows(await get(url,ct)).Take(6);
        }
        return rows.Where(r=>r.Component.Length is >0 and <180 && r.Date.Length<64)
            .DistinctBy(x=>(x.Component,x.Version)).OrderByDescending(x=>Version.Parse(x.Version)).Take(60).ToArray();
    }
    // Reference metadata only, from the model-specific pages above. Never used for installation.
    static VendorRelease[] Reference(VendorSource source,int windows,bool nitro)=>source.Kind switch{
        "acer" when windows==10=>[
            new("Áudio · Realtek","6.0.8971.1","2020-11-02"),
            new("Bluetooth · Atheros","10.0.0.910","2020-11-02"),
            new("Chipset · AMD","2.07.13.2209","2020-11-02"),
            new("Ethernet · Realtek","10.039.0212.2020","2020-11-02"),
            new("Touchpad · ELANTECH","13.6.15.1","2020-11-02"),
            new("Touchpad · Synaptics","19.0.25.10","2021-07-07"),
            new("Vídeo · AMD","27.20.1028.1","2020-11-02"),
            new("Vídeo · NVIDIA","27.21.14.5167","2021-07-07"),
            new("Wi-Fi · Atheros","12.0.0.910","2020-11-02")],
        "amd"=>[new("Adrenalin · Windows "+windows,"26.12.1","2026-12-02")],
        "nv" when nitro && source.Product.Equals("GeForce GTX 1650",StringComparison.OrdinalIgnoreCase)=>
            [new("Game Ready · notebook","621.01","2026-10-21",null,"https://www.nvidia.com/en-us/drivers/details/282413/")],
        _=>[]
    };
    record Saved(DateTimeOffset Time,VendorRelease[] Rows);
    public static Task<VendorResult[]> Search(VendorSource[] plan,Host host,bool online,CancellationToken ct)=>
        Search(plan,host,online,Storage.UserRoot,Get,ct);
    internal static async Task<VendorResult[]> Search(VendorSource[] plan,Host host,bool online,string root,
        Func<string,CancellationToken,Task<string>> get,CancellationToken ct)
    {
        int windows=Version.Parse(host.Version).Build>=22000?11:10;
        async Task<VendorResult> Run(VendorSource source)
        {
            if(source.Kind=="manual")return new(source,[],"Consulta manual no portal oficial");
            var path=Path.Combine(root,"Fabricantes",Matching.Digest(source.Kind+"|"+source.Product+"|"+windows)+".json");
            Saved? saved=null;
            try{
                if(File.Exists(path) && new FileInfo(path).Length<512000){
                    Archives.Ordinary(path);
                    saved=JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(path));
                    if(saved?.Rows is not {Length:>0 and <=60} || saved.Time>DateTimeOffset.UtcNow ||
                        saved.Rows.Any(r=>r==null || !Version.TryParse(r.Version,out _) || string.IsNullOrEmpty(r.Component)))saved=null;
                }
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){saved=null;}
            var fallback=saved?.Rows??Reference(source,windows,plan.Any(p=>p.Kind=="acer"));
            string cached=saved==null?(fallback.Length==0?"Sem consulta salva":"Referência offline de 13/12/2026 · pode haver versões mais recentes"):$"Cache de {saved.Time.LocalDateTime:g}";
            if(!online || saved?.Time>DateTimeOffset.UtcNow.AddDays(-1))return new(source,fallback,cached);
            try{
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(20));
                var rows=await Fetch(source,windows,get,limit.Token);
                if(rows.Length==0)throw new InvalidDataException("Nenhuma versão reconhecida na resposta.");
                try{
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    Archives.Ordinary(Path.GetDirectoryName(path)!);
                    Manifests.Atomic(path,JsonSerializer.SerializeToUtf8Bytes(new Saved(DateTimeOffset.UtcNow,rows)));
                }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){return new(source,rows,"Online · cache indisponível");}
                return new(source,rows,"Online");
            }catch(Exception e) when(e is not OutOfMemoryException){
                return new(source,fallback,(ct.IsCancellationRequested?"Busca interrompida":e.Message)+" · "+cached,true);
            }
        }
        return await Task.WhenAll(plan.Select(Run));
    }
}
