using Core;
using static ScannerCases;

static class CatalogLookupCases
{
    public static void Run()
    {
        var id=Guid.NewGuid();
        var html=$"<a id='{id}_link'>Vendor &amp; Co</a>";
        Check(MicrosoftCatalog.ReadResults(html).Single().Title=="Vendor & Co","título do catálogo");
        Check(MicrosoftCatalog.ReadResults("We did not find any results for X").Length==0,"consulta vazia explícita");
        Reject<InvalidDataException>(()=>MicrosoftCatalog.ReadResults("<html>Proxy indisponível</html>"));
        Check(MicrosoftCatalog.SearchUrl(@"PCI\VEN_1&DEV_2").EndsWith("PCI%5CVEN_1%26DEV_2"),"escape do ID");
        Reject<ArgumentException>(()=>MicrosoftCatalog.SearchUrl("X\nY"));
        Task<CatalogHit[]> Lookup(string key,CancellationToken ct)=>key=="bad"
            ?throw new HttpRequestException("offline"):Task.FromResult(MicrosoftCatalog.ReadResults(html));
        var r=CatalogLookup.Collect(["A","a","bad","B"],Lookup,null,default).GetAwaiter().GetResult();
        Check(r.Queries==3 && r.Failures.Length==1 && r.Packages.Single().MatchedIds.SequenceEqual(["A","B"]),"falhas parciais e deduplicação");
        var failed=CatalogLookup.Collect(["bad"],Lookup,null,default).GetAwaiter().GetResult();
        Check(failed.Failures.Length==failed.Queries && failed.Packages.Length==0,"falha total");
        Reject<OperationCanceledException>(()=>CatalogLookup.Collect(["A"],Lookup,null,new CancellationToken(true)).GetAwaiter().GetResult());
        Console.WriteLine("Microsoft Update Catalog OK (simulado)");
    }
}
