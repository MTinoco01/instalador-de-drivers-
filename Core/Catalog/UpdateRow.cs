using System.Text.RegularExpressions;

namespace Core;

// Uma oferta WUA é evidência de disponibilidade. O plano continua dependendo do INF.
public sealed record UpdateRow(Offer Offer,Device? Device,string Match)
{
    public string Name=>Device?.Name??"Sem associação local";
    public string Installed=>Device?.DriverVersion??"—";
    public string Provider=>Offer.Provider??"Não informado";
    public string Offered=>TitleVersion(Offer.Title)?.ToString()??"Não informada";
    public string Date=>Offer.DriverDate?.ToString("dd/MM/yyyy")??"—";
    public bool IndicatesNewerVersion =>
        Device is { ActiveProblem:null } d && Match=="Hardware" &&
        !string.IsNullOrWhiteSpace(d.Provider) && string.Equals(d.Provider,Offer.Provider,StringComparison.OrdinalIgnoreCase) &&
        !(d.DriverDate is DateOnly installed && Offer.DriverDate<installed) &&
        Version.TryParse(Installed,out var old) && TitleVersion(Offer.Title) is Version next && next>old;

    public string Assessment
    {
        get
        {
            if(Device==null)return "Conferir dispositivo";
            if(Device.DriverDate is DateOnly installed && Offer.DriverDate<installed)return "Data anterior";
            if(Device.ActiveProblem==28 && Device.InfPath==null)return "Sem vínculo instalado";
            if(Match!="Hardware")return "Revisar compatibilidade";
            if(string.IsNullOrWhiteSpace(Device.Provider) ||
               !string.Equals(Device.Provider,Offer.Provider,StringComparison.OrdinalIgnoreCase))return "Conferir fornecedor";
            if(!Version.TryParse(Installed,out var old) || TitleVersion(Offer.Title) is not Version next)return "Conferir INF";
            return next<old?"Versão anterior":next==old?"Mesma versão":"Versão maior no título";
        }
    }
    internal static Version? TitleVersion(string title)
    {
        var m=Regex.Match(title,@"(?:^|\s)([0-9]{1,5}(?:\.[0-9]{1,5}){3})\s*$",RegexOptions.CultureInvariant);
        return m.Success && Version.TryParse(m.Groups[1].Value,out var v) &&
            new[]{v.Major,v.Minor,v.Build,v.Revision}.All(n=>n<=65535)?v:null;
    }
    public static UpdateRow[] Map(IEnumerable<Device> devices,IEnumerable<Offer> offers)
    {
        var present=devices.Where(d=>d.Presence==Presence.Present).ToArray();
        var rows=new List<UpdateRow>();
        foreach(var offer in offers.DistinctBy(o=>(o.Id,o.Revision)))
        {
            int before=rows.Count;
            if(!string.IsNullOrWhiteSpace(offer.Hardware))
            foreach(var d in present)
            {
                if(d.HardwareIds.Contains(offer.Hardware,StringComparer.OrdinalIgnoreCase))rows.Add(new(offer,d,"Hardware"));
                else if(d.CompatibleIds.Contains(offer.Hardware,StringComparer.OrdinalIgnoreCase))rows.Add(new(offer,d,"Compatível"));
            }
            if(rows.Count==before)rows.Add(new(offer,null,"Sem ID correspondente"));
        }
        return rows.OrderBy(x=>x.Device==null).ThenBy(x=>x.Name).ThenBy(x=>x.Offer.Title).ToArray();
    }
}
