using Core;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using static ScannerCases;

static class DownloadCases
{
    const string Url="https://aka.ms/test.cab";
    const string Tag="\"v1\"";
    static readonly byte[] All=[1,2,3,4];
    static readonly string Hash=Convert.ToHexString(SHA256.HashData(All));

    sealed class Script(params Func<HttpRequestMessage,HttpResponseMessage>[] steps):HttpMessageHandler
    {
        int index;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Check(index<steps.Length,"requisição HTTP inesperada");
            return Task.FromResult(steps[index++](request));
        }
        public void Done()=>Check(index==steps.Length,"requisições HTTP pendentes");
    }

    static HttpResponseMessage Body(byte[] bytes,bool partial=false)
    {
        var response=new HttpResponseMessage(partial?HttpStatusCode.PartialContent:HttpStatusCode.OK)
            {Content=new ByteArrayContent(bytes)};
        response.Headers.ETag=EntityTagHeaderValue.Parse(Tag);
        if(partial)response.Content.Headers.ContentRange=new ContentRangeHeaderValue(2,3,4);
        return response;
    }
    static HttpResponseMessage Redirect(string url)
    {
        var response=new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location=new Uri(url);
        return response;
    }
    static HttpResponseMessage Full(HttpRequestMessage request)
    {
        Check(request.Headers.Range==null && request.Headers.IfRange==null,"reinício sem Range");
        return Body(All);
    }
    static HttpResponseMessage Tail(HttpRequestMessage request)
    {
        Check(request.Headers.Range?.Ranges.Single().From==2 && request.Headers.IfRange?.EntityTag?.ToString()==Tag,"retomada condicional");
        return Body([3,4],true);
    }
    static async Task Fail<T>(Func<Task> action) where T:Exception
    {
        try{await action();}catch(T){return;}
        throw new Exception($"Esperado {typeof(T).Name}");
    }
    public static async Task Run(string root)
    {
        foreach(string mode in new[]{"normal","redirect","corrupt","range","expired","weak","broken","ignored","changed"})
        {
            string dir=Path.Combine(root,mode);
            string first="https://download.microsoft.com/a.cab";
            string second=mode=="redirect"?"https://download.microsoft.com/b.cab":first;
            HttpResponseMessage Interrupt(HttpRequestMessage request)
            {
                var response=Body(mode=="corrupt"?[9,9]:[1,2]);
                response.Content.Headers.ContentLength=4;
                if(mode=="weak")response.Headers.ETag=new EntityTagHeaderValue(Tag,true);
                return response;
            }
            HttpResponseMessage Resume(HttpRequestMessage request)
            {
                if(mode is "weak" or "broken")return Full(request);
                if(mode=="expired")return new(HttpStatusCode.RequestedRangeNotSatisfiable);
                if(mode=="ignored")return Body(All);
                var response=Tail(request);
                if(mode=="range")response.Content.Headers.ContentRange=new ContentRangeHeaderValue(1,2,4);
                if(mode=="changed")response.Headers.ETag=new EntityTagHeaderValue("\"v2\"");
                return response;
            }
            var steps=new List<Func<HttpRequestMessage,HttpResponseMessage>>{_=>Redirect(first),Interrupt,_=>Redirect(second),Resume};
            if(mode is "redirect" or "corrupt" or "range" or "expired" or "changed")steps.Add(Full);
            var script=new Script(steps.ToArray());
            using var client=new HttpClient(script);
            Task<string> Fetch()=>Download.Fetch(client,dir,Url,Hash,default);
            await Fail<EndOfStreamException>(Fetch);
            if(mode=="broken")File.WriteAllText(Directory.GetFiles(dir,"*.etag",SearchOption.AllDirectories).Single(),"invalid");
            string file=await Fetch();
            Check(File.ReadAllBytes(file).SequenceEqual(All),"conteúdo após retomada "+mode);
            File.Delete(file+".json");
            Check(await Fetch()==file && File.Exists(file+".json"),"recuperação dos metadados do cache");
            script.Done();
        }
        var invalid=new Script(Full,_=>Redirect("https://example.invalid/file.cab"));
        using var http=new HttpClient(invalid);
        string rejected=Path.Combine(root,"rejected");
        await Fail<CryptographicException>(()=>Download.Fetch(http,rejected,Url,new string('0',64),default));
        Check(!Directory.EnumerateFiles(rejected,"payload.cab",SearchOption.AllDirectories).Any(),"hash inválido não publicado");
        await Fail<InvalidDataException>(()=>Download.Fetch(http,rejected,Url,null,default));
        await Fail<OperationCanceledException>(()=>Download.Fetch(http,rejected,Url,null,new CancellationToken(true)));
        invalid.Done();
        Console.WriteLine("Downloads simulados OK: 9 modos de retomada, cache, hash, origem e cancelamento");
    }
}
