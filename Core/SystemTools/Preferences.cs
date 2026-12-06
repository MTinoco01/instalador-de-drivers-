using System.Text.Json;

namespace Core;

public record IgnoreRule(string Scope,string Key,string Reason,DateTimeOffset Until)
{
    public bool Applies(Device d,Target t)=>Until>DateTimeOffset.UtcNow && Scope switch {
        "Pacote"=>Key==t.Hash,"Instância"=>Key==Matching.Digest(d.InstanceId.ToUpperInvariant()),
        "Hardware"=>d.HardwareKeys.Any(k=>Matching.Digest(k.Canonical)==Key),_=>false};
}
public sealed class Preferences
{
    public Preference Order {get;set;}
    public bool AutoScan {get;set;}=true;
    public bool ShowIgnored {get;set;}
    public List<IgnoreRule> Ignored {get;set;}=[];
    static string PathName=>Path.Combine(Storage.UserRoot,"preferences.json");
    public static Preferences Load()=>File.Exists(PathName)?
        JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(PathName),Manifests.Wire)??new():new();
    public void Save()=>Manifests.Atomic(PathName,JsonSerializer.SerializeToUtf8Bytes(this,Manifests.Wire));
}
