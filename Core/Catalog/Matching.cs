using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Core;

public enum Preference { StabilityFirst, LatestFirst }
public record ModelId(string Value, string Kind, int Position);
public record Oem(string Vendor,string Model,string Sku);
public record Target(string Id,string Release,string Hash,string Inf,string Cat,string Models,string Section,
    string Provider,Guid ClassGuid,string Arch,int Major,int Minor,int MinBuild,int? MaxBuild,
    DateOnly Date,Version Version,ModelId[] Ids,string Role="base",int? Product=null,int? Suite=null,
    string Scope="ihv",string Risk="normal",string Stability="pilot",string Certification="unknown",
    Oem[]? Machines=null,string[]? Dependencies=null,long Bytes=0,string? Evidence=null);
public record Revocation(string Kind,string Key,string Reason,DateTimeOffset Effective);
public record MatchRequest(string[] Hardware,string[] Compatible,string Arch,Version OS,Guid ClassGuid,
    DateOnly? Date,Version? Version,string? Provider,bool Bound,bool Present,uint? Problem,
    Preference Preference=Preference.StabilityFirst,Oem? Machine=null,int Product=1,int Suite=0,bool Uncertain=false)
{
    public static MatchRequest From(Device d,Host h,Preference p,Oem? machine=null) =>
        new(d.HardwareIds,d.CompatibleIds,h.Architecture,System.Version.Parse(h.Version),d.ClassGuid,
            d.DriverDate,System.Version.TryParse(d.DriverVersion,out var v)?v:null,d.Provider,
            !string.IsNullOrWhiteSpace(d.InfPath),d.Presence==Presence.Present,d.ActiveProblem,p,machine,
            Uncertain:d.ConfigRet!=0 || d.Issues.Count!=0);
    public void Validate()
    {
        if (Hardware==null || Compatible==null || OS==null || OS.Build<0 || Arch is not ("x64" or "arm64") ||
            !Enum.IsDefined(Preference) || Hardware.Length+Compatible.Length>1500 ||
            Hardware.Concat(Compatible).Any(x=>!Matching.ValidId(x)))
            throw new ArgumentException("Consulta inválida. Use IDs completos e uma plataforma suportada.");
    }
}
public record Candidate(Target Target,string Decision,string[] Reasons,string Token,int Pair,int DeviceOrder,int ModelOrder)
{
    public string Summary => string.Join(" · ",Reasons);
}
public static class Matching
{
    public static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length<=512 && !id.Any(char.IsControl);
    public static string Digest(string text)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static bool Eq(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static bool Fits(Oem a,Oem b)=>Eq(a.Vendor,b.Vendor)&&Eq(a.Model,b.Model)&&Eq(a.Sku,b.Sku);
    public static bool Revoked(Target t,IEnumerable<Revocation> rules,DateTimeOffset now) =>
        rules.Any(r=>r.Effective<=now && r.Kind.ToLowerInvariant() switch {
            "artifact" or "sha256"=>Eq(r.Key,t.Hash), "release"=>Eq(r.Key,t.Release),
            "target" or "inf_target"=>Eq(r.Key,t.Id), "provider"=>Eq(r.Key,t.Provider), _=>true });
    public static Candidate[] Rank(MatchRequest q,IEnumerable<Target> targets,Revocation[] rules,DateTimeOffset now)
    {
        q.Validate();
        var ids=Codec.Keys(q.Hardware).Select(x=>(x.Raw,x.Ordinal,Kind:0))
            .Concat(Codec.Keys(q.Compatible).Select(x=>(x.Raw,x.Ordinal,Kind:1))).ToArray();
        var result=new List<Candidate>();
        foreach(var t in targets)
        {
            var hit=(from d in ids from m in t.Ids where Eq(d.Raw,m.Value)
                let pair=d.Kind*2+(m.Kind=="hardware"?0:1)
                orderby pair,d.Ordinal,m.Position select new {pair,d,m}).FirstOrDefault();
            if(hit==null) continue;
            var block=new List<string>();
            var review=new List<string>();
            if(!q.Present || q.Uncertain || q.Problem is 22 or 45) block.Add("Presença ou estado inadequado");
            if(!Eq(t.Arch,q.Arch) || t.Major!=q.OS.Major || t.Minor!=q.OS.Minor || q.OS.Build<t.MinBuild ||
                q.OS.Build>t.MaxBuild || (t.Product is int p && p!=q.Product) ||
                (t.Suite is int mask && (mask&q.Suite)!=mask)) block.Add("Plataforma incompatível");
            if(q.ClassGuid!=Guid.Empty && q.ClassGuid!=t.ClassGuid && !(q.Problem==28 && !q.Bound &&
                q.ClassGuid==new Guid("4d36e97e-e325-11ce-bfc1-08002be10318"))) block.Add("Classe diferente");
            if(t.Stability is not ("validated" or "pilot") || Revoked(t,rules,now)) block.Add("Suspenso ou revogado");
            if((t.Scope=="oem" || t.Machines?.Length>0) &&
                (q.Machine==null || t.Machines?.Any(m=>Fits(m,q.Machine))!=true)) block.Add("Modelo OEM sem confirmação");
            if(t.Dependencies?.Length>0 || t.Role!="base") block.Add("Exige plano de componentes");
            if(t.Risk!="normal") block.Add("Classe sensível ou crítica");
            if(hit.pair!=0) review.Add("Correspondência por ID compatível");
            if(q.Hardware.Any(x=>x.Contains("SUBSYS_",StringComparison.OrdinalIgnoreCase)) &&
                !hit.d.Raw.Contains("SUBSYS_",StringComparison.OrdinalIgnoreCase) && t.Machines?.Length is not >0)
                review.Add("Modelo OEM não confirmado");
            if(q.Bound)
            {
                if(q.Version==null || q.Date==null || string.IsNullOrWhiteSpace(q.Provider) || !Eq(t.Provider,q.Provider))
                    review.Add("Linha instalada incomparável");
                if(t.Date<q.Date || (q.Version!=null && t.Version<q.Version)) block.Add("Downgrade de data ou versão");
                if(t.Date==q.Date && t.Version==q.Version) block.Add("Mesma versão e data");
            }
            else review.Add("Sem vínculo confirmado para backup. A alternativa fica disponível apenas para análise.");
            if(q.Problem==28) review.Add("Código 28. Confirme a origem do dispositivo antes de escolher um pacote.");
            if(q.Problem is not (null or 28)) review.Add("Investigar a falha antes de instalar");
            if(t.Certification!="whcp" || string.IsNullOrWhiteSpace(t.Evidence)) review.Add("Certificação WHCP não comprovada");
            string decision=block.Count>0?"Bloqueado":review.Count>0?"Revisar":"Elegível para verificação";
            var reason=new[]{"Hardware → hardware","Hardware → compatível","Compatível → hardware","Compatível → compatível"}[hit.pair];
            result.Add(new(t,decision,[reason,..block,..review],hit.d.Raw,hit.pair,hit.d.Ordinal,hit.m.Position));
        }
        return result.OrderBy(c=>c.Decision=="Bloqueado"?2:c.Decision=="Revisar"?1:0)
            .ThenBy(c=>c.Pair).ThenByDescending(c=>c.Target.Scope=="oem")
            .ThenByDescending(c=>q.Preference==Preference.StabilityFirst && c.Target.Stability=="validated")
            .ThenByDescending(c=>c.Target.Version).ThenByDescending(c=>c.Target.Date)
            .ThenBy(c=>c.DeviceOrder).ThenBy(c=>c.ModelOrder).ThenBy(c=>c.Target.Id,StringComparer.Ordinal).ToArray();
    }
}
