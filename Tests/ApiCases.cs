using Core;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static ScannerCases;

internal static class ApiCases
{
    public static async Task Run(string source,string root,string fixture,MatchRequest query)
    {
        string server=Directory.CreateDirectory(Path.Combine(root,"server")).FullName;
        foreach(string path in Directory.EnumerateFiles(source))
            if(Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".dll" or ".json")
                File.Copy(path,Path.Combine(server,Path.GetFileName(path)));
        File.WriteAllText(Path.Combine(server,"portable.flag"),"teste");
        string data=Path.Combine(server,"Dados");
        var package=Ingest.Folder(fixture,"fixture",data);
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})
            {BaseAddress=new Uri($"http://127.0.0.1:{port}"),Timeout=TimeSpan.FromSeconds(8)};
        using var key=ECDsa.Create();
        var secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        long minimum=1;bool pinned=false;
        async Task<Manifest<JsonElement>> Get(string path,HttpContent? body=null)
        {
            using var response=body==null?await client.GetAsync(path):await client.PostAsync(path,body);
            Check(response.StatusCode==HttpStatusCode.OK && response.Headers.CacheControl?.NoStore==true,"HTTP "+path+" · "+response.StatusCode);
            var signed=JsonSerializer.Deserialize<Signed>(await response.Content.ReadAsStringAsync(),Manifests.Wire)!;
            if(!pinned)
            {
                key.ImportSubjectPublicKeyInfo(File.ReadAllBytes(Path.Combine(data,"password-catalog-public.der")),out _);
                pinned=true;
            }
            var result=Manifests.Verify<JsonElement>(key,signed,path,minimum,DateTimeOffset.UtcNow);
            minimum=result.Revision;
            return result;
        }
        async Task Expect(HttpRequestMessage request,HttpStatusCode expected)
        {
            using(request)
            using(var response=await client.SendAsync(request))
                Check(response.StatusCode==expected,$"{request.RequestUri} · esperado {expected}, recebido {response.StatusCode}");
        }
        StringContent Query()=>new(JsonSerializer.Serialize(query,Manifests.Wire),Encoding.UTF8,"application/json");
        string id="";
        for(int pass=0;pass<2;pass++)
        {
            var start=new ProcessStartInfo(Path.Combine(server,"CatalogService.exe"),$"{port} --password-key")
                {WorkingDirectory=server,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
            using var process=Process.Start(start)!;
            try
            {
                await process.StandardInput.WriteLineAsync(secret);
                if(pass==0)await process.StandardInput.WriteLineAsync(secret);
                process.StandardInput.Close();
                var line=await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(25));
                Check(line?.Contains("/v1/index")==true,"inicialização do catálogo isolado");
                for(int attempt=0;;attempt++)
                {
                    try{using var probe=await client.GetAsync("/v1/index");probe.EnsureSuccessStatusCode();break;}
                    catch(HttpRequestException) when(attempt<50 && !process.HasExited){await Task.Delay(100);}
                }
                long previous=minimum;var index=await Get("/v1/index");
                string release=index.Data.GetProperty("releases").EnumerateArray().Single().GetProperty("id").GetString()!;
                if(pass==1)
                {
                    Check(release==id && index.Revision==previous,"mesma publicação após reinício");
                    Check((await Get("/v1/revocations")).Data.GetArrayLength()==1,"revogação persistida");
                    continue;
                }
                // Separate requests share a pinned key and must return the same revision.
                var batch=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>client.GetAsync("/v1/index")));
                try
                {
                    foreach(var response in batch)
                    {
                        Check(response.IsSuccessStatusCode,"consulta simultânea · "+response.StatusCode);
                        var signed=JsonSerializer.Deserialize<Signed>(await response.Content.ReadAsStringAsync(),Manifests.Wire)!;
                        var snapshot=Manifests.Verify<JsonElement>(key,signed,"/v1/index",index.Revision,DateTimeOffset.UtcNow);
                        Check(snapshot.Revision==index.Revision,"revisão estável em paralelo");
                    }
                }
                finally{foreach(var response in batch)response.Dispose();}
                id=release;
                string route="/v1/releases/"+Uri.EscapeDataString(id);
                var before=await Get(route);
                Check(!before.Data.GetProperty("revoked").GetBoolean(),"release inicial");
                var hits=await Get("/v1/matches",Query());
                Check(hits.Data.GetProperty("matches").EnumerateArray().Any(x=>x.GetProperty("decision").GetString()!="Bloqueado"),"alternativa antes da revogação");
                Check((await Get("/v1/revocations")).Data.GetArrayLength()==0,"lista inicial vazia");
                Catalog.Revoke("artifact",package.Hash,"teste",data);
                var after=await Get(route);
                Check(after.Revision>before.Revision && after.Data.GetProperty("revoked").GetBoolean(),"revogação altera revisão");
                var matches=(await Get("/v1/matches",Query())).Data.GetProperty("matches");
                Check(matches.GetArrayLength()>0 && matches.EnumerateArray().All(x=>x.GetProperty("decision").GetString()=="Bloqueado"),"revogação bloqueia todas as alternativas");
                await Expect(new(HttpMethod.Get,"/v1/releases/missing"),HttpStatusCode.NotFound);
                var origin=new HttpRequestMessage(HttpMethod.Get,"/v1/index");origin.Headers.Add("Origin","https://example.invalid");
                await Expect(origin,HttpStatusCode.Forbidden);
                var host=new HttpRequestMessage(HttpMethod.Get,"/v1/index");host.Headers.Host="example.invalid";
                await Expect(host,HttpStatusCode.Forbidden);
                await Expect(new(HttpMethod.Post,"/v1/matches"){Content=new StringContent("{}")},HttpStatusCode.UnsupportedMediaType);
                await Expect(new(HttpMethod.Post,"/v1/matches"){Content=new StringContent("{",Encoding.UTF8,"application/json")},HttpStatusCode.BadRequest);
                await Expect(new(HttpMethod.Post,"/v1/matches"){Content=new StringContent(new string(' ',270000),Encoding.UTF8,"application/json")},HttpStatusCode.RequestEntityTooLarge);
            }
            finally{if(!process.HasExited)process.Kill();process.WaitForExit();}
        }
        Console.WriteLine("API local OK · quatro rotas assinadas, revogação, reinício e rejeição de requisições inválidas");
    }
}
