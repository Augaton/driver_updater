namespace DriverUpdater.Drivers;

/// <summary>A device present in the PC and the driver it uses (if any).</summary>
public sealed class DeviceDriver
{
    public required string DeviceId { get; init; }
    public required string Name { get; init; }
    /// <summary>Windows' device class: Display, Net, Media, HIDClass…</summary>
    public required string Class { get; init; }
    public required string Provider { get; init; }
    public required string Version { get; init; }
    public required DateTime? Date { get; init; }
    public required bool? Signed { get; init; }
    /// <summary>Device Manager's error code; 0 means working.</summary>
    public required int Problem { get; init; }
    public required string InfName { get; init; }
    public required IReadOnlyList<string> HardwareIds { get; init; }
    /// <summary>When Windows last put a driver on it, see <see cref="InstallDate"/>; <see cref="Date"/> is the maker's.</summary>
    public DateTime? InstalledOn { get; init; }
    /// <summary>
    /// The compatible IDs that still name this very chip ("PCI\VEN_10EC&amp;DEV_8168", which
    /// Realtek's driver targets), see <see cref="ChipIds"/>: Windows Update may give one of them
    /// as the ID an update is for.
    /// </summary>
    public IReadOnlyList<string> CompatibleIds { get; init; } = [];
    /// <summary>The version "Revenir au pilote précédent" took off this device, see <see cref="RolledBackDrivers"/>; null when it never did.</summary>
    public System.Version? RolledBackFrom { get; init; }

    /// <summary>Whether a Windows Update driver reported for this ID is meant for this device.</summary>
    public bool Matches(string id) =>
        HardwareIds.Contains(id, StringComparer.OrdinalIgnoreCase) || CompatibleIds.Contains(id, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Of a device's compatible IDs, those naming its chip ("&amp;DEV_", "&amp;PID_"), not a whole
    /// class ("PCI\CC_0200", "USB\Class_03") or only the controller it hangs on ("CTLR_DEV_"):
    /// those are shared by many devices and would pair updates with the wrong driver.
    /// </summary>
    public static IReadOnlyList<string> ChipIds(IEnumerable<string> compatibleIds) =>
        compatibleIds.Where(id => ChipId.IsMatch(id)).ToList();

    static readonly System.Text.RegularExpressions.Regex ChipId =
        new(@"(?<!CTLR_)DEV_|PID_", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>"PCI", "USB", "HDAUDIO"…: the part of the device ID before the first backslash.</summary>
    public string Bus => DeviceId.Split('\\')[0].ToUpperInvariant();
    public bool HasDriver => Version.Length > 0 && Problem != 28;
    /// <summary>Not working, for another reason than being switched off on purpose.</summary>
    public bool NeedsAttention => Problem is not (0 or 22);
    public bool IsMicrosoft => Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);
    public System.Version? ParsedVersion => System.Version.TryParse(Version, out var v) ? v : null;

    public string Status => Problem switch
    {
        0 => HasDriver ? "OK" : L.T("Aucun pilote"), // as the summary above the list and the report count it
        22 => L.T("Désactivé"),
        28 => L.T("Aucun pilote"),
        _ => L.F("Erreur {0}", Problem),
    };

    public string DateText => Date is { } d ? d.ToString("dd/MM/yyyy") : "—";
    public string SignedText => Signed switch { true => L.T("Oui"), false => L.T("Non"), null => "—" };

    public bool IsOlderThan(int years, DateTime today) => Date is { } d && d < today.AddYears(-years);

    /// <summary>
    /// Whether a driver of this version and date would replace the device's with a newer one.
    /// Windows' generic driver, where a maker's is better (<see cref="CatalogScope.OnGenericDriver"/>),
    /// is numbered apart from the makers' (Microsoft's HD Audio 10.0.26100, Realtek's 6.0.9xxx):
    /// there, the dates compare instead.
    /// </summary>
    public bool WouldUpdate(Version? version, DateTime? date) =>
        !HasDriver || !Refuses(version) && (CatalogScope.OnGenericDriver(this)
            ? Date is not { } mine || date is not { } theirs || theirs > mine
            : ParsedVersion is not { } installed || version is null || version > installed);

    /// <summary>
    /// Whether this version was taken off with "Revenir au pilote précédent", or is older than the one that was:
    /// only a newer one is worth another try. One without a version does not say it is newer. A device left
    /// without any driver refuses none.
    /// </summary>
    public bool Refuses(Version? version) => HasDriver && RolledBackFrom is { } takenOff && (version is null || version <= takenOff);
}

/// <summary>
/// The drivers "Revenir au pilote précédent" took off, by kind of device: the newest version taken off each.
/// Without it, the next analysis would offer the same driver again, ticked, since it is newer than the one put back.
/// </summary>
public static class RolledBackDrivers
{
    public static Dictionary<string, string> With(IReadOnlyDictionary<string, string> known, DeviceDriver takenOff)
    {
        var all = new Dictionary<string, string>(known);
        // Windows' own driver is numbered apart from the makers' (10.0.26100): remembered, it would refuse every one of theirs.
        if (takenOff.ParsedVersion is { } version && !IsWindowsOwn(version) && (From(known, takenOff.DeviceId) is not { } before || version > before))
            all[Kind(takenOff.DeviceId)] = version.ToString();
        return all;
    }

    /// <summary>The version taken off this device or an identical one, if any.</summary>
    public static Version? From(IReadOnlyDictionary<string, string> known, string deviceId) =>
        known.TryGetValue(Kind(deviceId), out var text) && Version.TryParse(text, out var version) ? version : null;

    /// <summary>A driver that comes with Windows, numbered like it (10.0.26100.1): never above or below a maker's.</summary>
    public static bool IsWindowsOwn(Version version) => version is { Major: 10, Minor: 0, Build: >= 10240 };

    // The device ID without its last part, which only tells one unit or one port from another: a driver bad for a device is bad for its twin.
    static string Kind(string deviceId) => (deviceId.LastIndexOf('\\') is > 0 and var end ? deviceId[..end] : deviceId).ToUpperInvariant();
}

public static class InstalledDrivers
{
    /// <summary>
    /// Each installed driver under every hardware ID of its device, then under the compatible IDs
    /// that name its chip (<see cref="DeviceDriver.ChipIds"/>): the ID Windows Update reports for
    /// the device an update targets is one or the other.
    /// </summary>
    public static Dictionary<string, InstalledDriver> ByHardwareId(IEnumerable<DeviceDriver> devices)
    {
        var map = new Dictionary<string, InstalledDriver>(StringComparer.OrdinalIgnoreCase);
        var withDriver = devices.Where(d => d.HasDriver).ToList();
        // Hardware IDs first: a device's own ID wins over another's compatible one.
        foreach (var device in withDriver)
            foreach (var id in device.HardwareIds)
                map.TryAdd(id, new InstalledDriver(device.Version, device.Date));
        foreach (var device in withDriver)
            foreach (var id in device.CompatibleIds)
                map.TryAdd(id, new InstalledDriver(device.Version, device.Date));
        return map;
    }

    /// <summary>Whether an update for this hardware ID would bring back a driver taken off one of the devices it is for.</summary>
    public static bool Refused(IEnumerable<DeviceDriver> devices, string? hardwareId, Version? version) =>
        hardwareId is not null && devices.Any(d => d.Matches(hardwareId) && d.Refuses(version));
}

/// <summary>
/// The BIOS and the firmware of the PC's parts, which Windows handles as drivers of their own class.
/// Unlike a driver, one written to its chip stays there: neither a restore point nor the previous
/// driver takes it back, and a power cut while it is written can leave the PC unable to start.
/// </summary>
public static class Firmware
{
    public const string Class = "Firmware";
    public static readonly Guid ClassGuid = new("f2e7dd72-6468-4e36-b6f1-6488f42c1b52"); // devguid.h

    /// <param name="hardwareId">What the PC's own firmware lists for Windows to update starts with "UEFI\RES_".</param>
    public static bool Is(string? driverClass, string? hardwareId) =>
        Class.Equals(driverClass, StringComparison.OrdinalIgnoreCase)
        || hardwareId?.StartsWith(@"UEFI\RES_", StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>Which devices are worth a search in the Microsoft Update Catalog.</summary>
public static class CatalogScope
{
    /// <summary>Buses whose devices get drivers from their makers.</summary>
    static readonly HashSet<string> Buses = new(StringComparer.OrdinalIgnoreCase)
        { "PCI", "HDAUDIO", "INTELAUDIO", "USB", "ACPI", "HID" };

    /// <summary>
    /// Classes where a maker's driver beats Windows' generic one even when the generic one
    /// works: graphics, network, sound, Bluetooth, cameras, fingerprint readers.
    /// </summary>
    static readonly HashSet<string> WorthReplacingGeneric = new(StringComparer.OrdinalIgnoreCase)
        { "Display", "Net", "Media", "Bluetooth", "Camera", "Image", "Biometric" };

    /// <summary>
    /// Storage controllers, processors and firmware are left alone: a wrong one there stops Windows
    /// from starting at all, which no restore point can fix from inside Windows.
    /// </summary>
    public static readonly HashSet<string> BootCritical = new(StringComparer.OrdinalIgnoreCase)
        { "SCSIAdapter", "HDC", "DiskDrive", "Volume", "VolumeSnapshot", "Processor", "Computer", Firmware.Class };

    /// <summary>The same classes by GUID (devguid.h), for INF files that only give that.</summary>
    public static readonly HashSet<Guid> BootCriticalGuids =
    [
        new("4d36e97b-e325-11ce-bfc1-08002be10318"), // SCSIAdapter
        new("4d36e96a-e325-11ce-bfc1-08002be10318"), // HDC
        new("4d36e967-e325-11ce-bfc1-08002be10318"), // DiskDrive
        new("71a27cdd-812a-11d0-bec7-08002be2092f"), // Volume
        new("533c5b84-ec70-11d2-9505-00c04f79deaf"), // VolumeSnapshot
        new("50127dc3-0f36-415e-a6cc-4cb3be910b65"), // Processor
        new("4d36e966-e325-11ce-bfc1-08002be10318"), // Computer
        Firmware.ClassGuid,
    ];

    public static bool ShouldSearch(DeviceDriver device) =>
        device.HardwareIds.Count > 0
        && Buses.Contains(device.Bus)
        && !BootCritical.Contains(device.Class)
        && (!device.HasDriver || !device.IsMicrosoft || WorthReplacingGeneric.Contains(device.Class));

    /// <summary>
    /// On Windows' own driver, in a class where a maker's beats it. Firmware too: until its first
    /// update, a BIOS is on Windows' placeholder, numbered 10.0 like Windows and not 1.25 like the BIOS.
    /// </summary>
    public static bool OnGenericDriver(DeviceDriver device) =>
        device.HasDriver && device.IsMicrosoft && (WorthReplacingGeneric.Contains(device.Class) || Firmware.Is(device.Class, null));

    /// <summary>The devices to search, one per hardware ID (identical twins need one search).</summary>
    public static List<DeviceDriver> Select(IEnumerable<DeviceDriver> devices) =>
        devices.Where(ShouldSearch)
            .GroupBy(d => d.HardwareIds[0], StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
}

/// <summary>A driver package kept in Windows' driver store (C:\Windows\System32\DriverStore).</summary>
public sealed record StorePackage(string PublishedName, string OriginalName, string Provider, string Class,
    Version? Version, DateTime? Date, bool BootCritical, long Size)
{
    public string VersionText => Version?.ToString() ?? "—";
    public string DateText => Date is { } d ? d.ToString("dd/MM/yyyy") : "—";
    public string SizeText => Bytes.Format(Size);
}

/// <summary>
/// Old driver versions Windows keeps "just in case": every graphics driver update leaves
/// the previous one behind, close to 1 GB each. One may go when two newer versions of the
/// same driver are in the store (the newest, and the one before it that "Revenir au pilote
/// précédent" goes back to), no device uses it, it is not the one just below a version in use
/// (a newer package Windows did not pick can sit above that one), and Windows does not need it
/// to start.
/// </summary>
public static class DriverStoreRules
{
    public static List<StorePackage> Removable(IEnumerable<StorePackage> packages, ISet<string> inUse) =>
        Families(packages)
            .SelectMany(family =>
            {
                var newestFirst = family.OrderByDescending(p => p.Version).ThenByDescending(p => p.Date).ToList();
                var rollbacks = newestFirst.Skip(1).Where((_, i) => inUse.Contains(newestFirst[i].PublishedName)).ToHashSet();
                return newestFirst.Skip(2).Where(p => !p.BootCritical && !inUse.Contains(p.PublishedName) && !rollbacks.Contains(p));
            })
            .OrderByDescending(p => p.Size)
            .ToList();

    /// <summary>
    /// What a backup takes: of each driver, the versions devices use; the newest only when no device
    /// uses any (one unplugged). A newer version left beside the one in use would win when the backup
    /// is installed again, and bring back the trouble "Revenir au pilote précédent" got away from.
    /// Versions nobody uses would only be put back in the store, close to 1 GB each for a graphics driver.
    /// </summary>
    public static List<StorePackage> WorthBackingUp(IEnumerable<StorePackage> packages, ISet<string> inUse) =>
        Families(packages)
            .SelectMany(family =>
            {
                var used = family.Where(p => inUse.Contains(p.PublishedName)).ToList();
                return used.Count > 0 ? used : [family.OrderByDescending(p => p.Version).ThenByDescending(p => p.Date).First()];
            })
            .ToList();

    // The versions of one driver: same class, maker and INF name.
    static IEnumerable<IGrouping<(string, string, string), StorePackage>> Families(IEnumerable<StorePackage> packages) =>
        packages.GroupBy(p => (p.Class.ToLowerInvariant(), p.Provider.ToLowerInvariant(), p.OriginalName.ToLowerInvariant()));
}

/// <summary>
/// Windows Update's history mixes every kind of update, Defender's several a day among them: it is
/// read a page at a time, newest first, until enough of what is wanted is found or what is worth
/// reading ends. A page gives null for what it skips.
/// </summary>
public static class HistoryPages
{
    public static List<T> Collect<T>(int total, int pageSize, int max, Func<int, int, IEnumerable<T?>> readPage) where T : class
    {
        var found = new List<T>();
        for (int start = 0; start < total && found.Count < max; start += pageSize)
            foreach (var item in readPage(start, Math.Min(pageSize, total - start)))
                if (item is not null && found.Count < max) found.Add(item);
        return found;
    }
}

/// <summary>What the "Périphériques en erreur" page offers for a device.</summary>
public enum ProblemAction { None, FindDriver, DeviceManager }

public static class DeviceProblems
{
    /// <summary>
    /// A driver missing, broken or failing (Device Manager codes): a search in the catalog, as for a
    /// new device without one. A device turned off: Device Manager, where it is turned back on. A
    /// restart, resources or the hardware itself: nothing a click here would fix.
    /// </summary>
    public static ProblemAction ActionFor(int code) => code switch
    {
        1 or 3 or 10 or 18 or 24 or 28 or 31 or 39 or 43 => ProblemAction.FindDriver,
        22 => ProblemAction.DeviceManager,
        _ => ProblemAction.None,
    };

    /// <summary>
    /// The devices that worked before an install and no longer do. One that waits for a restart (14, 38),
    /// that is being removed or reset (21, 47, 54) or was unplugged meanwhile (45) is not broken.
    /// </summary>
    public static List<DeviceDriver> Broken(IEnumerable<DeviceDriver> before, IEnumerable<DeviceDriver> after)
    {
        var working = before.Where(d => d.HasDriver && d.Problem == 0).Select(d => d.DeviceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return after.Where(d => d.NeedsAttention && d.Problem is not (14 or 21 or 38 or 45 or 47 or 54) && working.Contains(d.DeviceId)).ToList();
    }
}

/// <summary>
/// What "Sauvegarde" makes: a folder with one subfolder per driver, named after its package in the
/// store ("oem12.inf"), each holding the driver's own INF. Restoring installs every INF it finds,
/// as administrator: any other folder (C:\, Downloads) would have all of its INFs installed.
/// </summary>
public static class BackupLayout
{
    /// <summary>
    /// The INF names of the drivers in a backup, or null when the folder is not one: an INF of its
    /// own, a subfolder not named like a store package, or no driver at all. A subfolder left empty
    /// (a driver pnputil refused to export) is no reason to refuse the rest.
    /// </summary>
    public static List<string>? Drivers(IReadOnlyList<(string Name, IReadOnlyList<string> Infs)> subfolders, int topLevelInfs)
    {
        if (topLevelInfs > 0 || subfolders.Count == 0 || subfolders.Any(s => !IsPackageName(s.Name))) return null;
        var drivers = subfolders.SelectMany(s => s.Infs).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return drivers.Count == 0 ? null : drivers;
    }

    public static bool IsPackageName(string name) =>
        name.Length > 7 && name.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
        && name.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) && name[3..^4].All(char.IsAsciiDigit) && name.Length <= 12;
}
