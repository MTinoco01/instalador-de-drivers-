namespace Core;

public sealed record CatalogCandidate(Guid Id,string Title,string[] MatchedIds);
public sealed record CatalogLookup(CatalogCandidate[] Packages,string[] Failures,int Queries)
{
    public static Task<CatalogLookup> Search(IEnumerable<string> ids,IProgress<string> progress,CancellationToken ct)
        =>Collect(ids,MicrosoftCatalog.Search,progress,ct);

    internal static async Task<CatalogLookup> Collect(IEnumerable<string> ids,
        Func<string,CancellationToken,Task<CatalogHit[]>> search,IProgress<string>? progress,CancellationToken ct)
    {
        var keys=ids.Where(Matching.ValidId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(keys.Length==0)throw new ArgumentException("Nenhum ID de hardware válido.");
        var hits=new Dictionary<Guid,(string Title,List<string> Ids)>();
        var errors=new List<string>();
        for(int i=0;i<keys.Length;i++)
        {
            ct.ThrowIfCancellationRequested();
            string key=keys[i];
            progress?.Report($"Consultando {i+1} de {keys.Length} · {key}");
            try
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(35));
                foreach(var hit in await search(key,timeout.Token).ConfigureAwait(false))
                {
                    if(!hits.TryGetValue(hit.Id,out var entry))hits[hit.Id]=entry=(hit.Title,[]);
                    if(!entry.Ids.Contains(key))entry.Ids.Add(key);
                }
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){errors.Add(key+" · tempo esgotado");}
            catch(Exception e) when(e is HttpRequestException or IOException or InvalidDataException or System.Text.RegularExpressions.RegexMatchTimeoutException or FormatException)
            {errors.Add(key+" · "+e.GetBaseException().Message);}
        }
        ct.ThrowIfCancellationRequested();
        return new(hits.Select(x=>new CatalogCandidate(x.Key,x.Value.Title,x.Value.Ids.ToArray())).ToArray(),errors.ToArray(),keys.Length);
    }
}
