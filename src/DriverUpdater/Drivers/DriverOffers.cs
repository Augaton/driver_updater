namespace DriverUpdater.Drivers;

/// <summary>What each source found, as the offers <see cref="DriverReport"/> compares: the same for an analysis and the weekly check.</summary>
public static class DriverOffers
{
    /// <summary>By the hardware ID Windows Update matched. Not the ones taken off with "Revenir au pilote précédent".</summary>
    public static List<(string HardwareId, DriverOffer Offer)> From(IEnumerable<DriverUpdate> updates) =>
        updates.Where(u => !u.RolledBack).Select(u => (u.HardwareId ?? "", From(u))).ToList();

    /// <summary>By the device's first hardware ID: the newest version found for it.</summary>
    public static Dictionary<string, DriverOffer> From(IEnumerable<CatalogDriver> found) =>
        found.GroupBy(c => c.HardwareId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => From(g.First().Entry), StringComparer.OrdinalIgnoreCase);

    /// <summary>By device instance ID.</summary>
    public static Dictionary<string, DriverOffer> From(IEnumerable<DeviceDriver> devices, IReadOnlyDictionary<string, NvidiaRelease> releases) =>
        devices.Where(d => releases.ContainsKey(d.DeviceId))
            .ToDictionary(d => d.DeviceId, d => NvidiaModel.Offer(releases[d.DeviceId], d.ParsedVersion ?? new Version(32, 0, 0, 0)),
                StringComparer.OrdinalIgnoreCase);

    static DriverOffer From(DriverUpdate update)
    {
        var version = Catalog.VersionOf("", update.Title);
        var label = version is null ? update.Title : $"{version}" + (update.Date is { } d ? $" — {d:dd/MM/yyyy}" : "");
        return new DriverOffer(update.UpdateId, DriverOffer.WindowsUpdate, version, update.Date, label, update.Optional, update.IsFirmware);
    }

    static DriverOffer From(CatalogEntry entry) =>
        new(entry.UpdateId, DriverOffer.Catalog, entry.Version, entry.Date, entry.Label);
}
