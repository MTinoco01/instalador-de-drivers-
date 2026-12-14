namespace Core;

// Uma linha por instância. Títulos do catálogo público não comprovam compatibilidade.
public sealed record DriverChoice(Device Device, Version? Version, Candidate? Local = null,
    UpdateRow? Windows = null, CatalogLine? Catalog = null, bool CanUpdate = false)
{
    public static DriverChoice Select(Device device, IEnumerable<Candidate> local,
        IEnumerable<UpdateRow> windows, IEnumerable<CatalogLine> catalog)
    {
        Version.TryParse(device.DriverVersion, out var installed);
        bool Same(string? id) => device.InstanceId.Equals(id, StringComparison.OrdinalIgnoreCase);
        bool Newer(Version? version) => version != null && installed != null && version > installed;

        var indexed = local
            .Where(c => c.Decision != "Bloqueado" && !(c.Target.Date < device.DriverDate))
            .Select(c => new DriverChoice(device, c.Target.Version, Local: c,
                CanUpdate: Newer(c.Target.Version) && device.ActiveProblem == null && c.Pair == 0 &&
                    !string.IsNullOrWhiteSpace(device.Provider) &&
                    string.Equals(device.Provider, c.Target.Provider, StringComparison.OrdinalIgnoreCase)));
        var offers = windows.Where(w => Same(w.Device?.InstanceId) && !(w.Offer.DriverDate < device.DriverDate))
            .OrderByDescending(w => w.Offer.Revision)
            .Select(w => new DriverChoice(device, UpdateRow.TitleVersion(w.Offer.Title), Windows: w,
                CanUpdate: w.IndicatesNewerVersion));
        var hints = catalog.Where(c => Same(c.Instance) && c.Package.HasValue)
            .Select(c => new DriverChoice(device, UpdateRow.TitleVersion(c.Title), Catalog: c));

        // Prefira o INF já lido em caso de empate. Não promova sugestões acima de ofertas aplicáveis.
        return indexed.Concat(offers).Concat(hints)
            .Where(x => installed == null || x.Version == null || Newer(x.Version))
            .OrderByDescending(x => x.CanUpdate)
            .ThenByDescending(x => x.Version)
            .ThenByDescending(x => x.Local?.Target.Date)
            .FirstOrDefault() ?? new DriverChoice(device, null);
    }
}
