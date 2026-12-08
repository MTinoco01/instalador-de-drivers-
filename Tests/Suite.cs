using Core;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using static ScannerCases;

internal static class Suite
{
    public static void Run(string? catalogDir=null)
    {
        var now=DateTimeOffset.UtcNow;
        var cls=Guid.Parse("ca3e7ab9-b4c3-4ae6-8251-579ef933890f");
        const string id=@"USB\VID_1234&PID_5678";
        var q=new MatchRequest([id],[],"x64",new Version(10,0,26100),cls,new(2020,1,1),new(4,8,0,0),"Lab",true,true,null);
        var a=new Target("a","r",new string('a',64),"a.inf","a.cat","M","Install","Lab",cls,"x64",10,0,22000,null,
            new(2024,1,1),new(4,9,20,0),[new(id.ToLowerInvariant(),"hardware",0)],Stability:"validated");
        var win10=q with{OS=new Version(10,0,19045)};
        var legacy=a with{MinBuild=19041,MaxBuild=19045};
        Check(Matching.Rank(win10,[a],[],now).Single().Decision=="Bloqueado","Windows 10 rejeita INF exclusivo do 11");
        Check(Matching.Rank(win10,[legacy],[],now).Single().Decision!="Bloqueado","Windows 10 aceita faixa compatível");
        Check(Matching.Rank(q,[legacy],[],now).Single().Decision=="Bloqueado","limite superior de build");
        var b=a with { Id="b",Version=new Version(4,10,0,0),Stability="pilot" };
        Check(Matching.Rank(q,[b,a],[],now)[0].Target==a,"estabilidade");
        Check(Matching.Rank(q with{Preference=Preference.LatestFirst},[a,b],[],now)[0].Target==b,"versão numérica");
        foreach(var bad in new[]{a with{Arch="arm64"},a with{MinBuild=30000},a with{Date=new(2019,1,1)},
            a with{Version=new Version(4,7,0,0)},a with{Stability="hold"},a with{Scope="oem"},a with{Dependencies=["missing"]}})
            Check(Matching.Rank(q,[bad],[],now).Single().Decision=="Bloqueado","bloqueio "+bad.Id);
        Check(Matching.Rank(q with{Hardware=[id+"&REV_01"]},[a],[],now).Length==0,"sem substring");
        Check(Matching.Rank(q,[a],[new("artifact",a.Hash,"test",now)],now).Single().Decision=="Bloqueado","revogação");
        Check(Matching.Rank(q with{Hardware=[],Compatible=[id]},[a],[],now).Single().Pair==2,"compatível");
        var certified=a with{Certification="whcp",Evidence="fixture"};
        var unbound=q with{Problem=28,Bound=false,ClassGuid=Guid.Empty,Version=null,Date=null,Provider=null};
        Candidate Decide(MatchRequest request,Target target,params Revocation[] rules)=>
            Matching.Rank(request,[target],rules,now).Single();
        Check(Decide(q,certified).Decision.StartsWith("Elegível"),"candidato normal para verificação");
        var missing=Decide(unbound,certified);
        Check(missing.Decision=="Revisar" && missing.Summary.Contains("backup"),"código 28 sem vínculo");
        Check(Decide(q with{Problem=28},certified).Decision=="Revisar","código 28 com vínculo");
        Check(Decide(q with{Problem=43},certified).Decision=="Revisar","código 43 exige investigação");
        Check(Decide(unbound,certified,new Revocation("release",a.Release,"teste",now)).Decision=="Bloqueado","revogação prevalece sobre revisão");
        Check(Decide(q,certified,new Revocation("provider",a.Provider,"teste",now.AddMinutes(1))).Decision.StartsWith("Elegível"),"revogação futura");
        Check(Decide(q,certified,new Revocation("provider",a.Provider,"teste",now)).Decision=="Bloqueado","revogação na data efetiva");
        var arm=q with{Arch="arm64"};
        Check(Decide(arm,certified).Decision=="Bloqueado","ARM64 rejeita x64");
        Check(Decide(arm,certified with{Arch="arm64"}).Decision.StartsWith("Elegível"),"ARM64 compatível em simulação");
        Check(Decide(q with{Present=false},certified).Decision=="Bloqueado","ausente");
        Check(Decide(q with{Uncertain=true},certified).Decision=="Bloqueado","estado incerto");
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var view=new CatalogView([a,b],[]);
        var signed=Manifests.Sign(key,4,"test",view,now);
        Check(Manifests.Verify<CatalogView>(key,signed,"test",4,now).Data.Targets.Length==2,"assinatura");
        Reject<CryptographicException>(()=>Manifests.Verify<CatalogView>(key,signed with{Payload="e30"},"test",1,now));
        Reject<InvalidDataException>(()=>Manifests.Verify<CatalogView>(key,signed,"test",5,now));
        Reject<InvalidDataException>(()=>Manifests.Verify<CatalogView>(key,signed,"test",1,now.AddDays(2)));
        Reject<JsonException>(()=>JsonSerializer.Deserialize<Dictionary<string,int>>("{\"x\":1,\"x\":2}",Manifests.Wire));
        Reject<InvalidDataException>(()=>Download.Official("https://download.microsoft.com.evil.invalid/a"));
        Reject<InvalidDataException>(()=>Download.Official("http://download.microsoft.com/a"));
        Guid hit=Guid.NewGuid();
        Check(MicrosoftCatalog.Parse($"<a id='{hit}_link'> A &amp; B </a>").Single()==new CatalogHit(hit,"A & B"),"HTML");
        using var frames=new MemoryStream();
        Broker.Send(frames,0,new byte[]{1},default).GetAwaiter().GetResult();frames.Position=0;
        Reject<InvalidDataException>(()=>Broker.Receive(frames,1,default).GetAwaiter().GetResult());
        var root=Directory.CreateTempSubdirectory("Atualizador-suite-").FullName;
        try
        {
            foreach(var name in new[]{"../a","/root","C:/x","a:ads","NUL.txt","dir./x","a//b",@"a\..\x"})
                Reject<InvalidDataException>(()=>Archives.Inside(root,name));
            string badZip=Path.Combine(root,"bad.zip");
            using(var zip=ZipFile.Open(badZip,ZipArchiveMode.Create)) zip.CreateEntry("../escape");
            Reject<InvalidDataException>(()=>Archives.Extract(badZip,Path.Combine(root,"bad")));
            string bomb=Path.Combine(root,"bomb.zip");
            using(var zip=ZipFile.Open(bomb,ZipArchiveMode.Create))
            using(var stream=zip.CreateEntry("zeros",CompressionLevel.SmallestSize).Open()) stream.Write(new byte[3*1024*1024]);
            Reject<InvalidDataException>(()=>Archives.Extract(bomb,Path.Combine(root,"bomb")));
            string folder=Directory.CreateDirectory(Path.Combine(root,"sample")).FullName;
            File.WriteAllText(Path.Combine(folder,"sample.cat"),"fixture sem assinatura");
            File.WriteAllText(Path.Combine(folder,"sample.inf"),"""
                [Version]
                Signature="$Windows NT$"
                Class=Camera
                ClassGuid={ca3e7ab9-b4c3-4ae6-8251-579ef933890f}
                Provider=%Vendor%
                DriverVer=02/29/2024,4.10.0.0
                CatalogFile=sample.cat
                [Manufacturer]
                %Vendor%=Models,NTamd64.10.0...22000,NTarm64
                [Models.NTamd64.10.0...22000]
                %Device%=Install,USB\VID_1234&PID_5678,USB\Class_0e
                [Models.NTarm64]
                %Device%=Install,USB\VID_1234&PID_5678
                [Install]
                [Strings]
                Vendor="Lab"
                Device="Example"
                """.ReplaceLineEndings("\r\n"),System.Text.Encoding.Unicode);
            if(catalogDir!=null)ApiCases.Run(catalogDir,root,folder,q).GetAwaiter().GetResult();
            var report=Ingest.Folder(folder,"fixture",root);
            Check(report.Targets==2 && Ingest.Folder(folder,"fixture",root).Hash==report.Hash,"importação idempotente");
            var loaded=Catalog.Read(root,q);
            Check(loaded.Targets.Length==2 && loaded.Targets.All(t=>t.Provider=="Lab" && t.Certification=="unknown"),"SetupAPI e SQLite");
            Catalog.Revoke("artifact",report.Hash,"test",root);
            var revoked=Catalog.Read(root,q);
            Check(Matching.Rank(q,revoked.Targets,revoked.Revocations,DateTimeOffset.UtcNow).All(x=>x.Decision=="Bloqueado"),"revogação persistida");
            var cab=Path.Combine(root,"sample.cab");
            var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"makecab.exe")){
                WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true};
            start.ArgumentList.Add(Path.Combine(folder,"sample.inf"));start.ArgumentList.Add(cab);
            using var proc=System.Diagnostics.Process.Start(start)!;proc.WaitForExit();
            Check(proc.ExitCode==0,"criar CAB de teste");
            Archives.Extract(cab,Path.Combine(root,"cab"));
            Check(Archives.Sha(Path.Combine(root,"cab","sample.inf"))==Archives.Sha(Path.Combine(folder,"sample.inf")),"CAB");
        }
        finally{Directory.Delete(root,true);}
        Console.WriteLine("Matching, JWS, IPC, INF, catálogo, ZIP e CAB OK");
    }
}
