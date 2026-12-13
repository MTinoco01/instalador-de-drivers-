using Core;
using static ScannerCases;

static class BatchCases
{
    public static async Task Run()
    {
        Device D(string key,params string[] ids)=>new(){InstanceId=key,Presence=Presence.Present,HardwareIds=ids};
        var absent=D("absent","X");absent.Presence=Presence.Absent;
        Device[] devices=[D("one","A","a","B","C","D"),D("two","a"),D("none"),absent];
        var first=BatchCatalog.Plan(devices,false);
        Check(first.Length==1 && first[0].Devices.Length==2,"ID compartilhado, ausentes e duplicados");
        var plan=BatchCatalog.Plan(devices,true);
        Check(plan.Length==4,"todos os IDs válidos");
        var pages=new Dictionary<string,CatalogPage>(StringComparer.OrdinalIgnoreCase);
        var guid=Guid.NewGuid();
        int calls=0;
        Task<CatalogHit[]> Search(string id,CancellationToken ct)
        {
            calls++;
            if(id=="C")throw new HttpRequestException("simulado");
            return Task.FromResult<CatalogHit[]>(id=="D"?[]:[new(guid,"exemplo")]);
        }
        void Save(CatalogPage p)=>pages[p.Hardware]=p;
        await BatchCatalog.Run(plan,Save,Search,TimeSpan.Zero,default);
        var rows=BatchCatalog.Lines(plan,pages);
        Check(calls==4 && rows.Count(x=>x.Package==guid)==2,"uma consulta por ID e um pacote por dispositivo");
        Check(rows.Single(x=>x.Instance=="one" && x.Package==guid).Hardware.Length==2,"origem do pacote");
        Check(rows.Count(x=>x.Status=="Falha")==1 && rows.Count(x=>x.Status=="Sem resultados")==1,"falha distinta de vazio");
        pages.Clear();
        await BatchCatalog.Run(plan,Save,(_,_)=>throw new HttpRequestException("offline"),TimeSpan.Zero,default);
        Check(pages.Count==3 && BatchCatalog.Lines(plan,pages).Any(x=>x.Status=="Pendente"),"pausa por falhas consecutivas");
        pages.Clear();
        using var cancel=new CancellationTokenSource();
        try
        {
            await BatchCatalog.Run(plan,p=>{Save(p);cancel.Cancel();},Search,TimeSpan.Zero,cancel.Token);
            throw new Exception("Cancelamento ignorado");
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
        Check(pages.Count==1,"resultados parciais preservados");
        calls=0;
        await BatchCatalog.Run(plan.Where(q=>!pages.ContainsKey(q.Hardware)).ToArray(),Save,Search,TimeSpan.Zero,default);
        Check(calls==3 && pages.Count==4,"retomada sem repetir sucesso");
        var folder=Directory.CreateTempSubdirectory("catalog-cache-").FullName;
        try{
            var now=DateTimeOffset.UtcNow;
            var page=new CatalogPage("A",now,[new(guid,"pacote simulado")],null);
            Check(DiscoveryCache.Save(folder,page,now),"salvar consulta");
            var cached=DiscoveryCache.Read(folder,"a",now.AddHours(23));
            Check(cached?.Packages.Single().Id==guid,"reutilizar consulta após reabrir");
            Check(DiscoveryCache.Read(folder,"A",now.AddHours(24))==null,"expirar em 24 horas");
            Check(DiscoveryCache.Read(folder,"A",now.AddSeconds(-1))==null,"rejeitar data futura");
            Check(!DiscoveryCache.Fresh(page,"B",now),"rejeitar outro hardware");
            Check(!DiscoveryCache.Save(folder,page with{Error="falha"},now),"falha não substitui sucesso");
            Check(!DiscoveryCache.Save(folder,page with{Packages=[new(Guid.Empty,"inválido")]},now),"GUID inválido");
            var restored=new Dictionary<string,CatalogPage>(StringComparer.OrdinalIgnoreCase){["a"]=cached!};
            Check(BatchCatalog.Lines(first,restored).Count(x=>x.Package==guid)==2,"associação offline por dispositivo");
            var file=Directory.GetFiles(folder,"*.json",SearchOption.AllDirectories).Single();
            File.WriteAllText(file,"{");
            Check(DiscoveryCache.Read(folder,"A",now)==null,"cache corrompido ignorado");
            Check(DiscoveryCache.Save(folder,page with{Packages=[]},now),"guardar consulta vazia");
            Check(DiscoveryCache.Read(folder,"A",now)?.Packages.Length==0,"vazio não é falha");
            Console.WriteLine("Cache Microsoft OK: associação, expiração, falhas e recuperação (simulados)");
        }finally{Directory.Delete(folder,true);}
        Console.WriteLine("Pesquisa em lote OK · IDs compartilhados, falhas, cancelamento e retomada (simulados)");
    }
}
