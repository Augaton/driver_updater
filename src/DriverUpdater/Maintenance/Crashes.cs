using System.Globalization;

namespace DriverUpdater.Maintenance;

/// <summary>What Windows itself blames: the graphics driver, the hardware, or nothing a code tells.</summary>
public enum CrashCause { Graphics, Hardware, Unknown }

/// <summary>
/// A blue screen, with its stop code; or, without one, a graphics driver that stopped answering
/// and that Windows restarted while the PC went on.
/// </summary>
/// <param name="Driver">The graphics driver the event names ("nvlddmkm"); empty for a blue screen, whose event names none.</param>
public sealed record Crash(DateTime When, uint? StopCode, string Driver = "")
{
    public const string BlueScreens = "Microsoft-Windows-WER-SystemErrorReporting", Display = "Display", Nvidia = "nvlddmkm";

    /// <summary>From Microsoft's stop code reference: https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-code-reference2</summary>
    public CrashCause Cause => StopCode switch
    {
        null or 0xB4 or 0xEA or 0x10E or 0x113 or 0x116 or 0x117 or 0x119 => CrashCause.Graphics,
        0x7A or 0x80 or 0x9C or 0x124 or 0x12B => CrashCause.Hardware,
        _ => CrashCause.Unknown,
    };

    public string Title => StopCode is { } code ? L.F("Écran bleu 0x{0:X}", code) : L.T("Pilote graphique redémarré par Windows");

    public string Meaning => Cause switch
    {
        CrashCause.Graphics when StopCode is null => L.T("Il ne répondait plus : l'écran a pu se figer quelques secondes, ou le jeu se fermer."),
        CrashCause.Graphics => L.T("Le pilote de la carte graphique a échoué ou n'a plus répondu."),
        CrashCause.Hardware => L.T("Windows signale une erreur du matériel : surchauffe, mémoire, disque ou alimentation, plutôt qu'un pilote."),
        _ => L.T("Un pilote, la mémoire ou Windows : ce code seul ne dit pas lequel."),
    };

    public string WhenText => When.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);

    /// <summary>One event of Windows' System log, or null when it is not a crash.</summary>
    public static Crash? From(string provider, int id, DateTime when, IReadOnlyList<string> data) => (provider, id) switch
    {
        // "0x00000116 (0xffffc081, …)", written at the start-up that follows.
        (BlueScreens, 1001) when data.Count > 0 && data[0].Split(' ')[0] is ['0', 'x', .. var code]
            && uint.TryParse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var stop) => new(when, stop),
        (Display, 4101) => new(when, null, data.Count > 0 ? data[0] : ""),
        // NVIDIA's own event, in several wordings ("Reset TDR occurred on GPUID:100"); its other 153s are no restart.
        (Nvidia, 153) when data.Any(d => d.Contains("TDR", StringComparison.Ordinal)) => new(when, null, Nvidia),
        _ => null,
    };

    static readonly TimeSpan SameEpisode = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Newest first, what belongs together counted once: a graphics driver in trouble is restarted
    /// several times in a row, logged by Windows and by NVIDIA, and can end in a blue screen.
    /// </summary>
    public static List<Crash> Episodes(IEnumerable<Crash> crashes)
    {
        var episodes = new List<Crash>();
        foreach (var crash in crashes.OrderBy(c => c.When))
        {
            int last = crash.Cause == CrashCause.Graphics ? episodes.FindLastIndex(e => e.Cause == CrashCause.Graphics) : -1;
            if (last >= 0 && crash.When - episodes[last].When <= SameEpisode)
                episodes[last] = episodes[last] with
                {
                    StopCode = episodes[last].StopCode ?? crash.StopCode,
                    Driver = episodes[last].Driver.Length > 0 ? episodes[last].Driver : crash.Driver,
                };
            else
                episodes.Add(crash);
        }
        episodes.Reverse();
        return episodes;
    }
}

/// <param name="Since">How far back the log goes: before that, nothing is known.</param>
/// <param name="Crashes">Newest first.</param>
public sealed record CrashHistory(DateTime Since, List<Crash> Crashes);

/// <summary>A driver whose install the crashes follow, to go back from.</summary>
/// <param name="Graphics">Windows blames the graphics driver itself; otherwise only the dates point to this one.</param>
public sealed record CrashSuspect(DeviceDriver Device, DateTime Installed, int Crashes, bool Graphics)
{
    public string Name => Device.Name;

    public string Fact => Graphics
        ? L.F("{0} plantage(s) du pilote graphique depuis son installation le {1:dd/MM}, aucun avant.", Crashes, Installed)
        : L.F("{0} écran(s) bleu(s) depuis son installation le {1:dd/MM}, aucun avant.", Crashes, Installed);

    public string Advice => Graphics
        ? L.T("Si le pilote précédent met fin aux plantages, gardez-le jusqu'à la prochaine version.")
        : L.T("Windows ne nomme pas le pilote en cause : la date en fait une piste, pas une preuve.");
}

/// <summary>Which driver the crashes started with, from the date Windows installed each one.</summary>
public static class CrashSuspects
{
    static readonly TimeSpan Week = TimeSpan.FromDays(7);

    /// <summary>More drivers than this installed just before the crashes: Windows was upgraded, or reinstalled. None stands out.</summary>
    const int Most = 3;

    public static List<CrashSuspect> Find(CrashHistory history, IEnumerable<DeviceDriver> devices, DateTime now)
    {
        // Windows' own drivers come and go with its updates, and have no previous version to go back to.
        var drivers = devices.Where(d => d is { HasDriver: true, IsMicrosoft: false, InstalledOn: not null }).ToList();
        var cards = drivers.Where(d => IsDisplay(d) && d.Bus == "PCI").ToList(); // not the virtual screens of remote desktops

        var graphics = OnePerInstall(cards)
            .Select(card => (Card: card, Crashes: history.Crashes.Where(c => c.Cause == CrashCause.Graphics && Concerns(c, card, cards)).ToList()))
            .Where(s => StartedWith(s.Card, s.Crashes))
            .Select(s => new CrashSuspect(s.Card, s.Card.InstalledOn!.Value, s.Crashes.Count, Graphics: true))
            .ToList();

        var unnamed = history.Crashes.Where(c => c.Cause == CrashCause.Unknown).ToList();
        var dated = OnePerInstall(drivers).Where(d => StartedWith(d, unnamed)).ToList();
        if (dated.Count > Most) return graphics;
        return [.. graphics, .. dated.Where(d => graphics.All(g => g.Device != d))
            .Select(d => new CrashSuspect(d, d.InstalledOn!.Value, unnamed.Count, Graphics: false))];

        // At least two, the first within a week of the install; none before it, in a log that goes back
        // a week further; and still going on: a crash that has not come back for a week is over.
        bool StartedWith(DeviceDriver driver, List<Crash> crashes) =>
            crashes.Count >= 2 && driver.InstalledOn is { } installed && installed - history.Since >= Week
            && crashes[^1].When > installed && crashes[^1].When - installed <= Week && now - crashes[0].When <= Week;
    }

    static bool IsDisplay(DeviceDriver device) => device.Class.Equals("Display", StringComparison.OrdinalIgnoreCase);

    // One installer brings several drivers (NVIDIA's: the card, its sound, its USB-C port): one lead, not
    // three. The card speaks for them, and a real device rather than a software component.
    static List<DeviceDriver> OnePerInstall(IEnumerable<DeviceDriver> drivers) =>
        drivers.GroupBy(d => (d.Provider, d.InstalledOn!.Value.Date))
            .Select(g => g.OrderByDescending(IsDisplay).ThenBy(d => d.Class.StartsWith("Software", StringComparison.OrdinalIgnoreCase)).First())
            .ToList();

    // The event names a driver, so a maker. A blue screen names none: with two cards, nothing says which.
    static bool Concerns(Crash crash, DeviceDriver card, List<DeviceDriver> cards) =>
        Maker(crash.Driver) is { } maker ? card.DeviceId.Contains(maker, StringComparison.OrdinalIgnoreCase) : cards.Count == 1;

    static string? Maker(string driver) =>
        driver.StartsWith("nv", StringComparison.OrdinalIgnoreCase) ? "VEN_10DE"
        : driver.StartsWith("amd", StringComparison.OrdinalIgnoreCase) || driver.StartsWith("ati", StringComparison.OrdinalIgnoreCase) ? "VEN_1002"
        : driver.StartsWith("igfx", StringComparison.OrdinalIgnoreCase) ? "VEN_8086"
        : null;
}
