using DriverUpdater.Tuning;

namespace DriverUpdater.Drivers;

/// <summary>What the app last saw of a graphics card's driver: the version now, the one before it, and when it changed.</summary>
public sealed record GpuDriverMemory(string Name, string Seen, string? Previous, DateTime Changed)
{
    /// <summary>How long a downgrade is reported: long enough to be seen, short enough that a rollback made on purpose stops nagging.</summary>
    public static readonly TimeSpan Reported = TimeSpan.FromDays(30);

    /// <summary>The memory after looking at the card again: unchanged when the driver is the same one.</summary>
    /// <param name="rolledBackFrom">What this app took off the device (<see cref="RolledBackDrivers"/>): its going away is no news.</param>
    public static GpuDriverMemory Remember(GpuDriverMemory? old, string name, string version, DateTime now, Version? rolledBackFrom = null) =>
        old is null ? new(name, version, null, now)
        : old.Seen == version ? old with { Name = name }
        : new(name, version, Version.TryParse(old.Seen, out var seen) && seen <= rolledBackFrom ? null : old.Seen, now);

    /// <summary>
    /// Windows Update sometimes puts an older graphics driver back (Microsoft acknowledged it on
    /// some PCs). Said when the version went down since the last look; a first look says nothing.
    /// </summary>
    /// <param name="display">How to write a version: NVIDIA's own number ("621.24") rather than Windows'.</param>
    public PcCheck? Downgrade(DateTime now, Func<string, string> display) =>
        WentDown(now)
        // Microsoft's basic display driver ("10.0.…") after a failed install is a broken card, not an old driver put back.
        && !Previous!.StartsWith("10.", StringComparison.Ordinal) && !Seen.StartsWith("10.", StringComparison.Ordinal)
            ? new(Name, L.F("Pilote passé de {0} à {1} (constaté le {2:dd/MM})", display(Previous!), display(Seen), Changed), true,
                L.T("Windows Update a pu remettre un ancien pilote : Microsoft a reconnu ce défaut sur certains PC. Si ce n'est pas voulu, installez le plus récent depuis la page Carte graphique. Si vous êtes revenu en arrière exprès, ignorez ce message : il disparaît au bout de 30 jours."),
                L.T("Carte graphique"), "tab:GpuTab")
            : null;

    /// <summary>The same for the network, sound, Bluetooth and storage drivers: their version went down since the last look.</summary>
    public PcCheck? DeviceDowngrade(DateTime now) =>
        WentDown(now)
        // From Windows' own driver to the maker's: numbered apart, a lower number is not an older driver.
        && !RolledBackDrivers.IsWindowsOwn(Version.Parse(Previous!))
            ? new(Name, L.F("Pilote passé de {0} à {1} (constaté le {2:dd/MM})", Previous!, Seen, Changed), true,
                L.T("Un pilote plus ancien a remplacé celui-ci sans que l'appli y soit pour rien : une mise à jour de Windows, ou un programme. Si ce n'est pas voulu, cherchez le plus récent (Inventaire), ou réinstallez celui de votre sauvegarde. Si vous êtes revenu en arrière exprès, ignorez ce message : il disparaît au bout de 30 jours."),
                L.T("Inventaire"), "tab:InventoryTab")
            : null;

    bool WentDown(DateTime now) =>
        Previous is { } previous && Version.TryParse(previous, out var before) && Version.TryParse(Seen, out var after)
        && after < before && now - Changed < Reported;
}
