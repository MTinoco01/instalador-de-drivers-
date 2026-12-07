using Core;
using System.Net;
using System.Text.Json;
using System.Security.Cryptography;

var builder=WebApplication.CreateSlimBuilder(Array.Empty<string>());
bool passwordMode=args.Contains("--password-key");
args=args.Where(a=>a!="--password-key").ToArray();
int port=args.Length==0?47831:int.Parse(args.Single());
if(port<1024 || port>65535) throw new ArgumentOutOfRangeException(nameof(port));
builder.WebHost.ConfigureKestrel(k=>{
    k.Listen(IPAddress.Loopback,port);
    k.Limits.MaxRequestBodySize=256*1024;
    k.Limits.MaxConcurrentConnections=16;
    k.AddServerHeader=false;
});
builder.Logging.ClearProviders();
var app=builder.Build();
using(var db=Storage.Open(Database.Catalog,Storage.UserRoot)) {}
using var signingKey=passwordMode?PasswordKey.Open():Manifests.LocalKey();
// Serialize revision writes and signing within this server. The file lock still protects other processes.
using var publications=new SemaphoreSlim(1,1);
async Task<IResult> Publish(CancellationToken ct,Func<ECDsa,long,CatalogView,IResult> action)
{
    await publications.WaitAsync(ct);
    try{return Manifests.Publish(action,signingKey,passwordMode?"password-":"");}
    finally{publications.Release();}
}
app.Use(async (ctx,next)=>{
    if(ctx.Request.Host.Host!="127.0.0.1" || ctx.Request.Host.Port!=port ||
        ctx.Request.Headers.ContainsKey("Origin") || ctx.Connection.RemoteIpAddress?.Equals(IPAddress.Loopback)!=true)
    { ctx.Response.StatusCode=403;return; }
    ctx.Response.Headers.CacheControl="no-store";
    try {await next(ctx);}
    catch(Exception e) when(e is JsonException or ArgumentException or InvalidDataException)
    {ctx.Response.StatusCode=400;}
    catch(BadHttpRequestException e){ctx.Response.StatusCode=e.StatusCode;}
    catch(Exception){ctx.Response.StatusCode=503;}
});
IResult Response<T>(ECDsa key,long rev,string route,T data)=>
    Results.Json(Manifests.Sign(key,rev,route,data,DateTimeOffset.UtcNow),Manifests.Wire);
app.MapGet("/v1/index",(CancellationToken ct)=>Publish(ct,(key,rev,v)=>Response(key,rev,"/v1/index",new {
    channel="local",minimumClient="1.0.0",catalogSha256=Manifests.Hash(v),revocationsSha256=Manifests.Hash(v.Revocations),
    releases=v.Targets.GroupBy(t=>t.Release).Select(g=>new{id=g.Key,sha256=Manifests.Hash(g.ToArray())}).ToArray()
})));
app.MapGet("/v1/revocations",(CancellationToken ct)=>Publish(ct,(key,rev,v)=>Response(key,rev,"/v1/revocations",v.Revocations)));
app.MapGet("/v1/releases/{id}",(string id,CancellationToken ct)=>Publish(ct,(key,rev,v)=>{
    var targets=v.Targets.Where(t=>t.Release==id).ToArray();
    return targets.Length==0?Results.NotFound():Response(key,rev,"/v1/releases/"+id,new {
        targets,license="Consultar licença do fornecedor",mirror="local:sha256/"+targets[0].Hash,
        revoked=targets.Any(t=>Matching.Revoked(t,v.Revocations,DateTimeOffset.UtcNow))
    });
}));
app.MapPost("/v1/matches",async (HttpRequest request,CancellationToken ct)=>{
    if(!request.HasJsonContentType()) return (IResult)Results.StatusCode(415);
    var q=await JsonSerializer.DeserializeAsync<MatchRequest>(request.Body,Manifests.Wire,ct)??throw new JsonException();
    q.Validate();
    return await Publish(ct,(key,rev,v)=>Response(key,rev,"/v1/matches",new {
        requestSha256=Manifests.Hash(q),matches=Matching.Rank(q,v.Targets,v.Revocations,DateTimeOffset.UtcNow)
    }));
});
Console.WriteLine($"Catálogo local em http://127.0.0.1:{port}/v1/index");
app.Run();

