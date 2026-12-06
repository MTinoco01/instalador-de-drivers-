using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Core;

public static class Download
{
    static readonly HttpClient Http=new(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false,
        CheckCertificateRevocationList=true,AutomaticDecompression=DecompressionMethods.None})
        {Timeout=TimeSpan.FromMinutes(3)};
    public static Uri Official(string url)
    {
        var u=new Uri(url,UriKind.Absolute);
        string h=u.IdnHost.ToLowerInvariant();
        if(u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo.Length!=0 || u.Fragment.Length!=0 ||
            !(h is "www.catalog.update.microsoft.com" or "catalog.update.microsoft.com" or "aka.ms" or
                "download.microsoft.com" or "www.microsoft.com" or "builds.dotnet.microsoft.com" or
                "dotnetcli.blob.core.windows.net" or "download.visualstudio.microsoft.com" or
                "download.windowsupdate.com" or "download.microsoft.com.edgesuite.net" ||
                h.EndsWith(".download.windowsupdate.com",StringComparison.Ordinal) ||
                h.EndsWith(".delivery.mp.microsoft.com",StringComparison.Ordinal)))
            throw new InvalidDataException("Origem HTTPS não autorizada.");
        return u;
    }
    static async Task<HttpResponseMessage> Open(string url,Dictionary<string,string>? form,long offset,string? etag,CancellationToken ct)
    {
        var u=Official(url);
        for(int i=0;i<6;i++)
        {
            using var request=new HttpRequestMessage(form==null?HttpMethod.Get:HttpMethod.Post,u);
            if(form!=null) request.Content=new FormUrlEncodedContent(form);
            if(offset>0)
            {
                request.Headers.Range=new RangeHeaderValue(offset,null);
                request.Headers.IfRange=new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(etag!));
            }
            var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is <300 or >=400) return response;
            using(response)
            {
                if(form!=null || response.Headers.Location==null) throw new InvalidDataException("Redirecionamento inválido.");
                u=Official(new Uri(u,response.Headers.Location).AbsoluteUri);
            }
        }
        throw new InvalidDataException("Redirecionamentos demais.");
    }
    public static async Task<string> Text(string url,CancellationToken ct,Dictionary<string,string>? form=null)
    {
        using var response=await Open(url,form,0,null,ct);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(12*1024*1024,ct);
        return await response.Content.ReadAsStringAsync(ct);
    }
    public static async Task<string> FileAsync(string url,string? expected,CancellationToken ct)
    {
        if(expected!=null && (expected.Length!=64 || !expected.All(char.IsAsciiHexDigit))) throw new ArgumentException("SHA-256 inválido.");
        string dir=Path.Combine(Storage.UserRoot,"Downloads",Matching.Digest(url+"|"+expected));
        Directory.CreateDirectory(dir);Archives.Ordinary(dir);
        using var gate=new FileStream(Path.Combine(dir,"lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        string ext=Path.GetExtension(Official(url).AbsolutePath).ToLowerInvariant();
        string dest=Path.Combine(dir,"payload"+(ext is ".cab" or ".zip" or ".exe"?ext:".bin")),part=dest+".part",tag=part+".etag";
        if(expected!=null && File.Exists(dest) && Archives.Sha(dest).Equals(expected,StringComparison.OrdinalIgnoreCase)) return dest;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));ct=deadline.Token;
        for(int attempt=0;attempt<2;attempt++)
        {
            string? etag=File.Exists(tag)?File.ReadAllText(tag):null;
            long offset=etag!=null && File.Exists(part)?new FileInfo(part).Length:0;
            using var response=await Open(url,null,offset,etag,ct);
            var range=response.Content.Headers.ContentRange;
            bool append=response.StatusCode==HttpStatusCode.PartialContent;
            if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable ||
                (append && (offset==0 || range?.Unit!="bytes" || range.From!=offset || range.Length==null ||
                    range.To!=range.Length-1 || response.Headers.ETag?.ToString()!=etag)))
            { File.Delete(tag);continue; }
            if(!append) offset=0;
            if(!append && response.StatusCode!=HttpStatusCode.OK) throw new HttpRequestException("HTTP "+(int)response.StatusCode);
            long? total=append?range!.Length:response.Content.Headers.ContentLength;
            if(total is <=0 or >Archives.MaxBytes) throw new InvalidDataException("Tamanho inválido.");
            await using(var output=new FileStream(part,append?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None))
            {
                File.Delete(tag);
                if(response.Headers.ETag is {IsWeak:false} strong) File.WriteAllText(tag,strong.ToString());
                using var input=await response.Content.ReadAsStreamAsync(ct);
                byte[] b=new byte[65536];long n=offset;
                for(int k;(k=await input.ReadAsync(b,ct))>0;)
                {
                    if((n+=k)>Archives.MaxBytes || n>total) throw new InvalidDataException("Limite excedido.");
                    await output.WriteAsync(b.AsMemory(0,k),ct);
                }
                if(n==0 || (total!=null && n!=total)) throw new EndOfStreamException();
                output.Flush(true);
            }
            string actual=Archives.Sha(part);
            File.Delete(tag);
            if(expected!=null && !actual.Equals(expected,StringComparison.OrdinalIgnoreCase)) throw new CryptographicException("SHA-256 divergente.");
            File.Move(part,dest,true);
            Manifests.Atomic(dest+".json",JsonSerializer.SerializeToUtf8Bytes(new{url,sha256=actual,verifiedAgainstPin=expected!=null}));
            return dest;
        }
        throw new IOException("Não foi possível retomar a transferência.");
    }
}
