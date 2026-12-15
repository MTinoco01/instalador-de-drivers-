using System.Text.RegularExpressions;

namespace Core;

public static class DriverPlan
{
    public static string Priority(DriverChoice c)=>c.Device.ActiveProblem switch {
        28=>"Driver ausente",
        not null=>"Atenção",
        _=>Eligible(c)?"Recomendada":c.CanUpdate?"Opcional":"Revisar"
    };
    public static string Rating(DriverChoice c)=>c switch {
        {CanUpdate:false}=>"Revisar",
        {Local:null}=>"A verificar",
        {Local.Target.Stability:"validated"}=>"Validado",
        _=>"Piloto"
    };
    public static bool Eligible(DriverChoice c)
    {
        var d=c.Device;
        if(!c.CanUpdate || c.Version==null || d.Presence!=Presence.Present || d.ActiveProblem!=null ||
            d.ClassGuid==Guid.Empty || Policy.Risk(d.ClassGuid)!="normal" || d.DriverDate==null ||
            !Regex.IsMatch(d.InfPath??"",@"\Aoem[0-9]{1,8}\.inf\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            return false;
        return c.Local is {} local
            ? local.Pair==0 && local.Decision!="Bloqueado" && !local.Reasons.Contains("Modelo OEM não confirmado") &&
              local.Target.ClassGuid==d.ClassGuid && local.Target.Stability=="validated" && local.Target.Risk=="normal"
            : c.Windows?.IndicatesNewerVersion==true;
    }
    public static bool SameOffer(DriverChoice expected,DriverChoice current)=>
        Eligible(current) && current.Version==expected.Version &&
        Broker.Baseline(current.Device)==Broker.Baseline(expected.Device) &&
        (expected.Local!=null?current.Local?.Target.Id==expected.Local.Target.Id &&
            current.Local?.Target.Hash==expected.Local.Target.Hash:expected.Windows?.Offer==current.Windows?.Offer);
}
