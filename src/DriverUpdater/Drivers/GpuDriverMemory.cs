using DriverUpdater.Tuning;

namespace DriverUpdater.Drivers;

/// <summary>What the app last saw of a graphics card's driver: the version now, the one before it, and when it changed.</summary>
public sealed record GpuDriverMemory(string Name, string Seen, string? Previous, DateTime Changed)
{
    /// <summary>How long a downgrade is reported: long enough to be seen, short enough that a rollback made on purpose stops nagging.</summary>
    public static readonly TimeSpan Reported = TimeSpan.FromDays(30);

    /// <summary>The memory after looking at the card again: unchanged when the driver is the same one.</summary>
    public static GpuDriverMemory Remember(GpuDriverMemory? old, string name, string version, DateTime now) =>
        old is null ? new(name, version, null, now)
        : old.Seen == version ? old with { Name = name }
        : new(name, version, old.Seen, now);

    /// <summary>
    /// Windows Update sometimes puts an older graphics driver back (Microsoft acknowledged it on
    /// some PCs). Said when the version went down since the last look; a first look says nothing.
    /// </summary>
    /// <param name="display">How to write a version: NVIDIA's own number ("621.24") rather than Windows'.</param>
    public PcCheck? Downgrade(DateTime now, Func<string, string> display) =>
        Previous is { } previous && Version.TryParse(previous, out var before) && Version.TryParse(Seen, out var after)
        // Microsoft's basic display driver ("10.0.…") after a failed install is a broken card, not an old driver put back.
        && before.Major != 10 && after.Major != 10
        && after < before && now - Changed < Reported
            ? new(Name, L.F("Pilote passé de {0} à {1} (constaté le {2:dd/MM})", display(previous), display(Seen), Changed), true,
                L.T("Windows Update a pu remettre un ancien pilote : Microsoft a reconnu ce défaut sur certains PC. Si ce n'est pas voulu, installez le plus récent depuis la page Carte graphique. Si vous êtes revenu en arrière exprès, ignorez ce message : il disparaît au bout de 30 jours."),
                L.T("Carte graphique"), "tab:GpuTab")
            : null;
}
