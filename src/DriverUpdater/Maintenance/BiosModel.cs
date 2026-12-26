using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DriverUpdater.Maintenance;

/// <summary>The makers whose own latest BIOS version can be read. Acer, MSI, Gigabyte and ASRock refuse programs: see <see cref="BiosRules.MicrosoftBios"/>.</summary>
public enum BiosMaker { Lenovo, Dell, Hp, Asus }

/// <summary>Unclear: the two versions could not be compared, so neither "up to date" nor "outdated" is said.</summary>
public enum BiosVerdict { UpToDate, Update, Unclear }

/// <summary>What the PC's maker knows it by, as the firmware gives it (SMBIOS), and the BIOS it runs.</summary>
/// <param name="Sku">Dell's system ID ("0B65").</param>
/// <param name="Board">The motherboard's name ("TUF GAMING B650-PLUS WIFI"); at HP, its system ID ("8730").</param>
/// <param name="FirmwareId">What the firmware calls itself for updates (UEFI's ESRT), null on a PC without it.</param>
public sealed record BiosIdentity(string Maker, string Model, string Sku, string BoardMaker, string Board, string Version, Guid? FirmwareId = null);

/// <summary>The latest BIOS published for this PC, against the one it runs.</summary>
/// <param name="FromMicrosoft">Read in Microsoft's catalog, which may be behind the maker's site.</param>
public sealed record BiosRelease(string Version, DateTime? Date, BiosVerdict Verdict, bool FromMicrosoft = false)
{
    public override string ToString() => new InstalledDriver(Version, Date).ToString();
}

/// <summary>
/// Reads the makers' own lists of BIOS versions, and Microsoft's for the others. Nothing in them is
/// ever downloaded or run: a version and a date are shown, and only if they look like ones.
/// Anything unexpected gives null.
/// </summary>
public static partial class BiosRules
{
    public const string DellHost = "https://downloads.dell.com/", LenovoHost = "https://download.lenovo.com/", HpHost = "https://ftp.hp.com/";
    static readonly XNamespace Dell = "openmanage/cm/dm";

    /// <summary>
    /// A home-built PC is known by its motherboard, hence ASUS by either name. Lenovo and Dell come
    /// first: some of their PCs could have a board made by another.
    /// </summary>
    public static BiosMaker? MakerOf(BiosIdentity pc) =>
        Starts(pc.Maker, "LENOVO") ? BiosMaker.Lenovo
        : Starts(pc.Maker, "DELL") || Starts(pc.Maker, "ALIENWARE") ? BiosMaker.Dell
        : IsHp(pc) ? BiosMaker.Hp
        : Starts(pc.Maker, "ASUS") || Starts(pc.BoardMaker, "ASUS") ? BiosMaker.Asus
        : null;

    // Not just "HP": that would catch HPE's servers.
    static bool IsHp(BiosIdentity pc) =>
        pc.Maker.Equals("HP", StringComparison.OrdinalIgnoreCase) || Starts(pc.Maker, "HP ") || Starts(pc.Maker, "HEWLETT-PACKARD");

    static bool Starts(string name, string maker) => name.StartsWith(maker, StringComparison.OrdinalIgnoreCase);

    // ---- Lenovo: one list per machine type, then one file per BIOS ----------------------

    /// <summary>The list for this PC; its machine type is the first four characters of the model ("20XWCTO1WW").</summary>
    public static string? LenovoCatalogUrl(string model, bool windows11) =>
        LenovoType().Match(model) is { Success: true } type
            ? $"{LenovoHost}catalog/{type.Value.ToUpperInvariant()}_Win{(windows11 ? 11 : 10)}.xml" : null;

    /// <summary>The address of the BIOS file in a machine type's list; only on Lenovo's own server.</summary>
    public static string? LenovoBiosUrl(Stream catalog) =>
        Load(catalog)?.Descendants("package")
            .Where(p => p.Element("category")?.Value.Contains("BIOS", StringComparison.OrdinalIgnoreCase) == true)
            .Select(p => p.Element("location")?.Value.Trim())
            .FirstOrDefault(url => url is not null && url.StartsWith(LenovoHost, StringComparison.Ordinal) && Uri.IsWellFormedUriString(url, UriKind.Absolute));

    /// <summary>
    /// Lenovo's file says itself which installed versions are this BIOS, and which older ones it
    /// updates ("KWCN51W*"): no version is compared here. One in neither list is left unclear.
    /// </summary>
    public static BiosRelease? LenovoBios(Stream package, string installed)
    {
        if (Load(package)?.Root is not { } root) return null;
        bool Lists(string section) => root.Elements(section).Descendants("Level")
            .Where(level => !level.Ancestors("Not").Any())
            .Select(level => level.Value.Trim().TrimEnd('*'))
            .Any(start => start.Length >= 4 && Starts(installed, start));
        return Release((string?)root.Attribute("version"), Date(root.Element("ReleaseDate")?.Value, "yyyy-MM-dd"),
            Lists("DetectInstall") ? BiosVerdict.UpToDate : Lists("Dependencies") ? BiosVerdict.Update : BiosVerdict.Unclear);
    }

    // ---- Dell: one index of every model, then one list per model -------------------------

    public const string DellIndexUrl = DellHost + "catalog/CatalogIndexPC.cab";

    /// <summary>The address of a model's list, from its system ID; only on Dell's own server.</summary>
    public static string? DellCatalogUrl(Stream index, string sku) =>
        Load(index)?.Descendants(Dell + "GroupManifest").Where(group => IsFor(group, sku))
            .Select(group => (string?)group.Element(Dell + "ManifestInformation")?.Attribute("path"))
            .FirstOrDefault(path => path is not null && DellPath().IsMatch(path)) is { } found ? DellHost + found : null;

    /// <summary>The newest BIOS of a model's list, which keeps older ones, some published again since: their dates do not order them.</summary>
    public static BiosRelease? DellBios(Stream catalog, string sku, string installed)
    {
        var releases = Load(catalog)?.Descendants(Dell + "SoftwareComponent")
            .Where(c => (string?)c.Element(Dell + "ComponentType")?.Attribute("value") == "BIOS" && IsFor(c, sku))
            .Select(c => (Version: (string?)c.Attribute("vendorVersion") ?? "", Date: Date((string?)c.Attribute("releaseDate"), "MMMM dd, yyyy")))
            .Where(r => r.Version.Length > 0).ToList();
        if (releases is not { Count: > 0 }) return null;
        var latest = releases.Aggregate((best, next) => (Compare(next.Version, best.Version) ?? Nullable.Compare(next.Date, best.Date)) > 0 ? next : best);
        return Release(latest.Version, latest.Date, Judge(Compare(latest.Version, installed)));
    }

    static bool IsFor(XElement element, string sku) =>
        element.Descendants(Dell + "Model").Any(m => sku.Equals((string?)m.Attribute("systemID"), StringComparison.OrdinalIgnoreCase));

    // "1.9.0" and "1.10.0" as numbers, or Dell's older "A09" and "A12"; null for one of each, or anything else.
    static int? Compare(string a, string b)
    {
        if (DellOldVersion().IsMatch(a) && DellOldVersion().IsMatch(b)) return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        return System.Version.TryParse(a, out var x) && System.Version.TryParse(b, out var y) ? x.CompareTo(y) : null;
    }

    // ---- HP: one list per system ID, for its business PCs only -----------------------------

    /// <summary>The list for this PC, by the system ID its motherboard gives as its name ("8730").</summary>
    public static string? HpUrl(string board) =>
        HpSystemId().IsMatch(board) ? $"{HpHost}pub/pcbios/{board.ToUpperInvariant()}/{board.ToUpperInvariant()}.xml" : null;

    /// <summary>The newest BIOS of the list; the PC gives its own after its family ("S79 Ver. 01.25.00").</summary>
    public static BiosRelease? HpBios(Stream list, string installed)
    {
        var latest = Load(list)?.Descendants("Rel")
            .Select(r => (Version: (string?)r.Attribute("Ver") ?? "", Date: Date((string?)r.Attribute("Date"), "yyyy-MM-dd")))
            .Where(r => System.Version.TryParse(r.Version, out _))
            .OrderBy(r => System.Version.Parse(r.Version)).LastOrDefault();
        return latest is { Version: { } version, Date: var date }
            ? Release(version, date, Judge(Compare(version, HpInstalled().Match(installed).Groups[1].Value))) : null;
    }

    // ---- ASUS: what its support page asks for, undocumented --------------------------------

    public static string AsusUrl(string board) =>
        "https://www.asus.com/support/api/product.asmx/GetPDBIOS?website=global&model=" + Uri.EscapeDataString(board);

    /// <summary>
    /// The newest BIOS ASUS has released for a board, its betas left out. ASUS numbers them ("4016");
    /// a laptop reports its model first ("G614JV.331").
    /// </summary>
    public static BiosRelease? AsusBios(string json, string installed)
    {
        try
        {
            var answer = JsonSerializer.Deserialize<AsusAnswer>(json);
            var latest = (answer?.Result?.Obj ?? []).Where(group => group.Name == "BIOS").SelectMany(group => group.Files ?? [])
                .Where(file => file.IsRelease == "1" && AsusNumber(file.Version) is not null)
                .MaxBy(file => AsusNumber(file.Version));
            if (latest is null) return null;
            return Release(latest.Version, Date(latest.ReleaseDate, "yyyy/MM/dd"),
                Judge(AsusNumber(installed) is { } mine ? AsusNumber(latest.Version)!.Value.CompareTo(mine) : null));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    sealed record AsusAnswer(AsusResult? Result);
    sealed record AsusResult(List<AsusGroup>? Obj);
    sealed record AsusGroup(string? Name, List<AsusFile>? Files);
    sealed record AsusFile(string? Version, string? ReleaseDate, string? IsRelease);

    static int? AsusNumber(string? version) =>
        AsusVersion().Match(version ?? "") is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    // ---- The others: Microsoft's catalog, by the firmware's own ID ---------------------------

    /// <summary>The ID alone: with "UEFI\RES_{…}" around it, as Windows writes it, the search finds nothing.</summary>
    public static string MicrosoftUrl(Guid firmware) => Catalog.SearchUrl + firmware.ToString("D");

    /// <summary>
    /// The newest BIOS Microsoft has for this firmware ID. Some IDs are shared: one comes with
    /// Insyde's kit, and Acer, MSI and HONOR all left it as is. Windows Update tells their models
    /// apart, the catalog does not. So a list with two makers, or whose versions go down as time
    /// goes by, is taken for several models' and gives null.
    /// </summary>
    public static BiosRelease? MicrosoftBios(string page, BiosIdentity pc)
    {
        var found = Catalog.ParseSearch(page)
            .Where(e => e.Version is not null && e.Classification.Contains(Firmware.Class, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Date).ThenBy(e => e.Version).ToList();
        bool oneModel = found.Select(e => e.Title.Split(' ')[0]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
            && found.Zip(found.Skip(1)).All(pair => pair.First.Version <= pair.Second.Version);
        if (!oneModel) return null;

        var latest = found[^1];
        // Only a version found in the list proves that it was read the right way.
        var installed = CatalogVersions(pc).FirstOrDefault(version => found.Any(e => e.Version == version));
        return Release(latest.Version!.ToString(), latest.Date,
            Judge(installed is null ? null : latest.Version.CompareTo(installed))) is { } release
            ? release with { FromMicrosoft = true } : null;
    }

    /// <summary>
    /// The PC's BIOS version as its maker writes it in the catalog, going by what they call their
    /// packages there (December 2026); Acer has two ways. Empty for the others, never compared.
    /// </summary>
    static Version[] CatalogVersions(BiosIdentity pc)
    {
        static int Hex(Group digit) => Convert.ToInt32(digit.Value, 16);
        static int Number(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);
        if (IsHp(pc) && HpConsumerVersion().Match(pc.Version) is { Success: true } hp) // "F.26": 15.26.0.0
            return [new(0xF, Number(hp.Groups[1]), 0, 0)];
        if (Starts(pc.Maker, "Micro-Star") && MsiVersion().Match(pc.Version) is { Success: true } msi) // "E2651IMS.31A": 3.0.1.10
            return [new(Hex(msi.Groups[1]), 0, Hex(msi.Groups[2]), Hex(msi.Groups[3]))];
        if (Starts(pc.Maker, "Acer") && AcerVersion().Match(pc.Version) is { Success: true } acer) // "V1.17": 1.0.17.0 or 0.0.1.17
            return [new(Number(acer.Groups[1]), 0, Number(acer.Groups[2]), 0), new(0, 0, Number(acer.Groups[1]), Number(acer.Groups[2]))];
        return [];
    }

    // ---- Shared ---------------------------------------------------------------------------

    // Ahead of the published version (a beta, or one withdrawn since) counts as up to date.
    static BiosVerdict Judge(int? publishedAgainstInstalled) => publishedAgainstInstalled switch
    {
        null => BiosVerdict.Unclear,
        > 0 => BiosVerdict.Update,
        _ => BiosVerdict.UpToDate,
    };

    static BiosRelease? Release(string? version, DateTime? date, BiosVerdict verdict) =>
        version is not null && ShownVersion().IsMatch(version) ? new(version, date, verdict) : null;

    static DateTime? Date(string? text, string format) =>
        DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    static XDocument? Load(Stream xml)
    {
        try
        {
            using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[0-9][0-9A-Z]{3}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LenovoType();

    [GeneratedRegex(@"^(?:[A-Za-z0-9_-]+/)+[A-Za-z0-9_-]+\.cab\z")]
    private static partial Regex DellPath();

    [GeneratedRegex(@"^A[0-9]{2}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DellOldVersion();

    [GeneratedRegex(@"^[0-9A-F]{4}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HpSystemId();

    [GeneratedRegex(@"\bVer\. ?([0-9.]+)\z")]
    private static partial Regex HpInstalled();

    [GeneratedRegex(@"^F\.([0-9]{2})\z")]
    private static partial Regex HpConsumerVersion();

    [GeneratedRegex(@"\.([0-9A-F])([0-9A-F])([0-9A-F])\z")]
    private static partial Regex MsiVersion();

    [GeneratedRegex(@"^V?([0-9]{1,2})\.([0-9]{2})\z")]
    private static partial Regex AcerVersion();

    [GeneratedRegex(@"(?:^|\.)([0-9]{3,4})\z")]
    private static partial Regex AsusVersion();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._()-]{0,39}\z")]
    private static partial Regex ShownVersion();
}
