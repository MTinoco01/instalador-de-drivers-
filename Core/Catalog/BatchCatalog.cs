namespace Core;

public sealed record CatalogDevice(string Instance,string Name,string? Installed,uint? Problem);
public sealed record CatalogQuery(string Hardware,CatalogDevice[] Devices);
public sealed record CatalogPage(string Hardware,DateTimeOffset CheckedUtc,CatalogHit[] Packages,string? Error);
public sealed record CatalogLine(string Instance,string Device,string Installed,string Status,Guid? Package,string Title,string[] Hardware);

public static class BatchCatalog
{
    static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;

    public static CatalogQuery[] Plan(IEnumerable<Device> devices,bool allIds)
    {
        var map=new Dictionary<string,List<CatalogDevice>>(Eq);
        foreach(var d in devices.Where(x=>x.Presence==Presence.Present).DistinctBy(x=>x.InstanceId,Eq)
            .OrderByDescending(x=>x.ActiveProblem.HasValue).ThenBy(x=>x.Name))
        {
            var ids=d.HardwareIds.Where(Matching.ValidId).Distinct(Eq);
            foreach(string id in allIds?ids:ids.Take(1))
            {
                if(!map.TryGetValue(id,out var list))map[id]=list=[];
                list.Add(new(d.InstanceId,d.Name,d.DriverVersion,d.ActiveProblem));
            }
        }
        return map.Select(x=>new CatalogQuery(x.Key,x.Value.ToArray())).ToArray();
    }

    public static Task Scan(CatalogQuery[] plan,Action<CatalogPage> completed,CancellationToken ct)
        =>Run(plan,completed,MicrosoftCatalog.Search,TimeSpan.FromMilliseconds(450),ct);

    internal static async Task Run(CatalogQuery[] plan,Action<CatalogPage> completed,
        Func<string,CancellationToken,Task<CatalogHit[]>> search,TimeSpan delay,CancellationToken ct)
    {
        int failures=0;
        foreach(var q in plan.DistinctBy(x=>x.Hardware,Eq))
        {
            ct.ThrowIfCancellationRequested();
            var result=await CatalogLookup.Collect([q.Hardware],search,null,ct);
            var error=result.Failures.FirstOrDefault();
            completed(new(q.Hardware,DateTimeOffset.UtcNow,
                result.Packages.Select(p=>new CatalogHit(p.Id,p.Title)).ToArray(),error));
            failures=error==null?0:failures+1;
            if(failures>=3)return;
            await Task.Delay(delay,ct);
        }
    }

    public static CatalogLine[] Lines(CatalogQuery[] plan,IReadOnlyDictionary<string,CatalogPage> pages)
    {
        var rows=new List<CatalogLine>();
        foreach(var group in plan.SelectMany(q=>q.Devices.Select(d=>(d,q.Hardware))).GroupBy(x=>x.d.Instance,Eq))
        {
            var d=group.First().d;
            var packages=new Dictionary<Guid,(string Title,List<string> Keys)>();
            var states=new Dictionary<string,List<string>>();
            foreach(var entry in group)
            {
                string id=entry.Hardware;
                pages.TryGetValue(id,out var page);
                string? state=page==null?"Pendente":page.Error!=null?"Falha":page.Packages.Length==0?"Sem resultados":null;
                if(state!=null)
                {
                    if(!states.TryGetValue(state,out var keys))states[state]=keys=[];
                    keys.Add(id);
                    continue;
                }
                foreach(var hit in page!.Packages.DistinctBy(x=>x.Id))
                {
                    if(!packages.TryGetValue(hit.Id,out var item))packages[hit.Id]=item=(hit.Title,[]);
                    item.Keys.Add(id);
                }
            }
            foreach(var p in packages)rows.Add(new(d.Instance,d.Name,d.Installed??"—","Conferir INF",p.Key,p.Value.Title,p.Value.Keys.ToArray()));
            foreach(var s in states)rows.Add(new(d.Instance,d.Name,d.Installed??"—",s.Key,null,"",s.Value.ToArray()));
        }
        return rows.OrderByDescending(x=>x.Package.HasValue).ThenBy(x=>x.Device).ToArray();
    }
}
