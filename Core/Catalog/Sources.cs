using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace Core;

public record Offer(string Id,int Revision,string Title,string? Hardware,string? Provider,bool Downloaded,DateOnly? DriverDate=null);
public static class WindowsUpdates
{
    // O WUA aceita callbacks de automação com DISPID 0. Consulte as métricas
    // no mesmo thread que criou o job para não acessar a interface pelo callback.
    [ComVisible(true),ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class DownloadCallback
    {
        [DispId(0)] public void Invoke(object job,object args){}
    }
    internal static object DownloadUpdate(dynamic downloader,IProgress<TransferProgress>? transfer)
    {
        if(transfer==null)return downloader.Download();
        var callback=new DownloadCallback();
        dynamic job;
        try{job=downloader.BeginDownload(callback,callback,null);}
        catch(COMException ex) when(ex.HResult is unchecked((int)0x80004001) or unchecked((int)0x80004002) or unchecked((int)0x80070057)){
            // Sem suporte à chamada assíncrona ou aos callbacks de automação.
            return downloader.Download();
        }
        try{
            var meter=new TransferMeter(transfer);
            var started=Environment.TickCount64;
            while(!(bool)job.IsCompleted){
                if(Environment.TickCount64-started>1800000){
                    job.RequestAbort();
                    throw new TimeoutException("O Windows Update excedeu 30 minutos de download.");
                }
                try{
                    dynamic info=job.GetProgress();
                    try{meter.Report((long)info.TotalBytesDownloaded,(long)info.TotalBytesToDownload);}
                    finally{if(Marshal.IsComObject(info))Marshal.ReleaseComObject(info);}
                }catch(COMException){ /* O progresso pode ficar indisponível entre etapas. */ }
                Thread.Sleep(250);
            }
            return downloader.EndDownload(job);
        }finally{
            try{job.CleanUp();}
            finally{if(Marshal.IsComObject(job))Marshal.ReleaseComObject(job);}
        }
    }
    static dynamic Com(string name)=>Activator.CreateInstance(Type.GetTypeFromProgID(name,true)!)!;
    // O cache e a política de origem pertencem ao WUA. Nunca muda WSUS, serviço ou política do host.
    public static Offer[] Search(bool online=true)=>Run(null,online).Offers;
    public static string Fetch(Offer selected,IProgress<TransferProgress>? transfer=null,IProgress<string>? stage=null)=>Run(selected,true,transfer,stage).Folder??throw new InvalidOperationException("Oferta não disponível.");
    static (Offer[] Offers,string? Folder) Run(Offer? selected,bool online,IProgress<TransferProgress>? transfer=null,IProgress<string>? stage=null)
    {
        var owned=new Stack<object>();
        dynamic Keep(object x){owned.Push(x);return x;}
        try
        {
            dynamic session=Keep(Com("Microsoft.Update.Session"));
            session.ClientApplicationID="Atualizador local";
            dynamic search=Keep(session.CreateUpdateSearcher());
            search.Online=online;
            dynamic result=Keep(search.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'"));
            if((int)result.ResultCode!=2) throw new IOException("Pesquisa WUA incompleta.");
            dynamic updates=Keep(result.Updates);
            var offers=new List<Offer>();
            for(int i=0;i<(int)updates.Count;i++)
            {
                dynamic update=Keep(updates.Item(i)),identity=Keep(update.Identity);
                DateOnly? date=null;
                try { if(update.DriverVerDate is DateTime value && value.Year>=1980) date=DateOnly.FromDateTime(value); }
                catch(COMException) {}
                catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) {}
                string? Optional(Func<string?> read)
                {
                    try{return read();}
                    catch(COMException){return null;}
                    catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){return null;}
                }
                var offer=new Offer((string)identity.UpdateID,(int)identity.RevisionNumber,(string)update.Title,
                    Optional(()=>(string?)update.DriverHardwareID),Optional(()=>(string?)update.DriverProvider),(bool)update.IsDownloaded,date);
                offers.Add(offer);
                if(selected?.Id!=offer.Id || selected.Revision!=offer.Revision) continue;
                if(!(bool)update.EulaAccepted) throw new InvalidOperationException("Revise a licença no Windows Update. O aplicativo não aceita termos automaticamente.");
                if(!offer.Downloaded)
                {
                    dynamic collection=Keep(Com("Microsoft.Update.UpdateColl"));
                    collection.Add(update);
                    dynamic downloader=Keep(session.CreateUpdateDownloader());
                    downloader.Updates=collection;
                    stage?.Report("Baixando pelo Windows Update");
                    dynamic receipt=Keep(DownloadUpdate((object)downloader,transfer));
                    if((int)receipt.ResultCode!=2 || !(bool)update.IsDownloaded) throw new IOException("Download WUA incompleto.");
                }
                string folder=Path.Combine(Storage.UserRoot,"WUA",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                stage?.Report("Copiando do cache do Windows");
                update.CopyFromCache(folder,true);
                return (offers.ToArray(),folder);
            }
            return (offers.ToArray(),null);
        }
        finally {foreach(object item in owned) if(Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);}
    }
}
public record CatalogHit(Guid Id,string Title);
public static class MicrosoftCatalog
{
    const string Site="https://www.catalog.update.microsoft.com/";
    static MatchCollection Find(string data,string pattern)=>Regex.Matches(data,pattern,
        RegexOptions.Singleline|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    internal static CatalogHit[] Parse(string html)=>Find(html,@"<a\b[^>]*\bid\s*=\s*['""]([0-9a-f-]{36})_link['""][^>]*>(.*?)</a>")
        .Select(m=>new CatalogHit(Guid.Parse(m.Groups[1].Value),WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value,"<[^>]*>","")).Trim()))
        .DistinctBy(x=>x.Id).Take(100).ToArray();
    public static string SearchUrl(string id)
    {
        if(!Matching.ValidId(id))throw new ArgumentException("ID de hardware inválido.");
        return Site+"Search.aspx?q="+Uri.EscapeDataString(id);
    }
    public static string DetailsUrl(Guid id)=>Site+"ScopedViewInline.aspx?updateid="+id.ToString("D");
    internal static CatalogHit[] ReadResults(string html)
    {
        var hits=Parse(html);
        if(hits.Length>0)return hits;
        if(Find(html,@"\bid\s*=\s*['""](?:ctl\d+_catalogBody_)?noResults(?:Text|Message)?['""]").Count>0 ||
           html.Contains("We did not find any results for",StringComparison.OrdinalIgnoreCase))return [];
        throw new InvalidDataException("Página não reconhecida. Confira a pesquisa no navegador.");
    }
    public static async Task<CatalogHit[]> Search(string id,CancellationToken ct)
        =>ReadResults(await Download.Text(SearchUrl(id),ct).ConfigureAwait(false));
    public static async Task<string[]> Links(Guid id,CancellationToken ct)
    {
        string ids=JsonSerializer.Serialize(new[]{new{size=0,updateID=id,uidInfo=id}});
        string html=await Download.Text(Site+"DownloadDialog.aspx",ct,new(){["updateIDs"]=ids});
        var links=Find(html,@"\.url\s*=\s*['""](https?://[^'""]+)['""]").Select(m=>WebUtility.HtmlDecode(m.Groups[1].Value))
            .Select(s=>s.StartsWith("http://",StringComparison.OrdinalIgnoreCase)?"https://"+s[7..]:s)
            .Select(Download.Official).Where(u=>u.AbsolutePath.EndsWith(".cab",StringComparison.OrdinalIgnoreCase))
            .Select(u=>u.AbsoluteUri).Distinct().Take(32).ToArray();
        return links.Length>0?links:throw new InvalidDataException("Nenhum CAB oficial reconhecido. A página pode ter mudado.");
    }
}
public record RuntimeSource(string Name,string Arch,string Url,string? Sha512=null);
public static class Runtimes
{
    public static RuntimeSource[] Fixed()=>new[]{"x86","x64","arm64"}.Select(a=>
        new RuntimeSource("Visual C++ v14",a,$"https://aka.ms/vc14/vc_redist.{a}.exe"))
        .Append(new RuntimeSource("DirectX June 2010","x86/x64","https://www.microsoft.com/en-us/download/details.aspx?id=8109")).ToArray();
    public static async Task<RuntimeSource[]> DotNet(int major,CancellationToken ct)
    {
        if(major is not (8 or 10)) throw new ArgumentOutOfRangeException(nameof(major));
        string url=$"https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/{major}.0/releases.json";
        using var doc=JsonDocument.Parse(await Download.Text(url,ct));
        var release=doc.RootElement.GetProperty("releases")[0];
        var rows=new List<RuntimeSource>();
        foreach(string kind in new[]{"runtime","windowsdesktop"})
        foreach(var f in release.GetProperty(kind).GetProperty("files").EnumerateArray())
        {
            string? rid=f.GetProperty("rid").GetString(),link=f.GetProperty("url").GetString();
            if(rid is not ("win-x64" or "win-arm64" or "win-x86") || link?.EndsWith(".exe")!=true) continue;
            rows.Add(new($".NET {major} {kind}",rid[4..],Download.Official(link).AbsoluteUri,f.GetProperty("hash").GetString()));
        }
        return rows.ToArray();
    }
    public static async Task<string> Verify(RuntimeSource source,string? sha256,CancellationToken ct)
    {
        string url=source.Url;
        if(url.EndsWith("id=8109",StringComparison.Ordinal))
        {
            string page=await Download.Text(url,ct);
            url=Regex.Match(page,@"https://download\.microsoft\.com/[^""'\s<>]+/directx_Jun2010_redist\.exe",RegexOptions.IgnoreCase,TimeSpan.FromSeconds(1)).Value;
            if(url.Length==0) throw new InvalidDataException("Link DirectX não encontrado na página oficial.");
        }
        if(source.Sha512==null && string.IsNullOrWhiteSpace(sha256)) throw new InvalidOperationException("Informe um SHA-256 obtido por fonte independente para esta versão.");
        string file=await Download.FileAsync(url,sha256,ct);
        using var stream=File.OpenRead(file);
        if(source.Sha512!=null && !Convert.ToHexString(SHA512.HashData(stream)).Equals(source.Sha512,StringComparison.OrdinalIgnoreCase))
            throw new CryptographicException("SHA-512 oficial divergente.");
        NativeTrust.FileSignature(file);
        string digest=Archives.Sha(file);
        Manifests.Atomic(file+".verified.json",JsonSerializer.SerializeToUtf8Bytes(new{source,sha256=digest,utc=DateTimeOffset.UtcNow}));
        return digest;
    }
}
