using Core;
using System.Windows;

namespace Ui;

public partial class MainWindow
{
    CancellationTokenSource? catalogWait;
    CatalogLine[] discovered=[];

    void LoadPages(IEnumerable<CatalogQuery> plan)
    {
        var now=DateTimeOffset.UtcNow;
        foreach(var q in plan){
            if(batchPages.TryGetValue(q.Hardware,out var page) && DiscoveryCache.Fresh(page,q.Hardware,now))continue;
            var saved=DiscoveryCache.Read(Storage.UserRoot,q.Hardware,now);
            if(saved!=null)batchPages[q.Hardware]=saved;
            else batchPages.Remove(q.Hardware);
        }
    }

    async Task<bool> Discover(Device[] devices,bool online,List<string> notes)
    {
        discovered=[];
        var plan=BatchCatalog.Plan(devices,false);
        LoadPages(plan);
        var work=plan.Where(q=>!batchPages.ContainsKey(q.Hardware)).ToArray();
        int saved=plan.Length-work.Length,done=0;
        bool cacheWarning=false;
        if(online && work.Length>0){
            using var scope=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            catalogWait=scope;
            ScanHint.Text=$"Catálogo Microsoft · 0 de {work.Length} IDs consultados";
            try{
                await BatchCatalog.Scan(work,page=>{
                    batchPages[page.Hardware]=page;
                    if(page.Error==null && !DiscoveryCache.Save(Storage.UserRoot,page,DateTimeOffset.UtcNow))cacheWarning=true;
                    ScanHint.Text=$"Catálogo Microsoft · {++done} de {work.Length} IDs consultados";
                },scope.Token);
            }
            catch(OperationCanceledException) when(scope.IsCancellationRequested){notes.Add("Busca interrompida. As consultas concluídas foram mantidas.");}
            finally{catalogWait=null;}
        }
        var lines=BatchCatalog.Lines(plan,batchPages);
        discovered=lines.Where(x=>x.Package!=null).ToArray();
        int failed=plan.Count(q=>batchPages.TryGetValue(q.Hardware,out var p) && p.Error!=null);
        int pending=plan.Length-saved-done;
        if(online || saved>0)
            notes.Add($"Catálogo Microsoft · {saved} IDs em cache, {done-failed} consultas novas, {discovered.Length} correspondências para conferir pelo INF.");
        if(online && plan.Length==0)notes.Add("Nenhum dispositivo presente informou um ID pesquisável.");
        if(online && (failed+pending)>0){
            var first=plan.Select(q=>batchPages.GetValueOrDefault(q.Hardware)?.Error).FirstOrDefault(x=>x!=null);
            notes.Add($"{failed} falhas e {pending} IDs pendentes. Use Catálogo Microsoft para retomar. {first}");
        }
        if(cacheWarning)notes.Add("Parte das consultas ficou disponível apenas nesta sessão.");
        return !online || failed+pending==0;
    }

    static string DescribeMatch(Option option)
    {
        var d=option.Device;
        var c=option.Match;
        var t=c.Target;
        string verdict=c.Decision switch{
            "Bloqueado"=>"Não instalar este pacote.",
            "Revisar"=>"Revise a compatibilidade antes de decidir.",
            _=>"Candidato para verificação de assinatura e backup."
        };
        return $"{d.Name}   ·   {verdict}\n"+
            $"Instalado   {d.DriverVersion??"sem versão"}   ·   {d.DriverDate:dd/MM/yyyy}   ·   {d.Provider??"fornecedor desconhecido"}\n"+
            $"Encontrado   {t.Version}   ·   {t.Date:dd/MM/yyyy}   ·   {t.Provider}   ·   {t.Arch}\n"+
            $"Avaliação   {c.Summary}\n\nINF   {t.Inf}\nSHA-256   {t.Hash}\n\n"+
            System.Text.Json.JsonSerializer.Serialize(c,new System.Text.Json.JsonSerializerOptions{WriteIndented=true});
    }

    async Task CompareImported(string instance,ImportReport[] reports)
    {
        var device=current?.Devices.FirstOrDefault(d=>string.Equals(d.InstanceId,instance,StringComparison.OrdinalIgnoreCase));
        if(device==null || current==null){output.Text="Pacote indexado. Faça outro scan para atualizar o inventário.";return;}
        var rows=await RankImported(device,reports);
        SelectDevice(device);
        choices.ItemsSource=rows;
        choices.SelectedIndex=rows.Length>0?0:-1;
        Navigate("Resultados");
        output.Text=(rows.Length==0?"Nenhum alvo não ignorado deste pacote corresponde ao dispositivo.":
            $"{device.Name} · {rows[0].Match.Decision} · {rows[0].Match.Summary}")+
            "\nNenhum driver foi instalado. Repita o SCAN para atualizar o resumo.\n"+ReportImport(reports);
    }

    async Task<Option[]> RankImported(Device device,ImportReport[] reports)
    {
        var query=MatchRequest.From(device,current!.Host,prefs.Order);
        var ranked=await Task.Run(()=>{
            var view=Catalog.Read(query:query);
            return Matching.Rank(query,view.Targets,view.Revocations,DateTimeOffset.UtcNow);
        });
        var hashes=reports.Select(r=>r.Hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ranked.Where(c=>hashes.Contains(c.Target.Hash) &&
            !prefs.Ignored.Any(i=>i.Applies(device,c.Target))).Select(c=>new Option(device,c)).ToArray();
    }
}
