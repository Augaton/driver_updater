namespace DriverUpdater.Drivers;

/// <summary>The page a click on the weekly notification opens.</summary>
public enum WeeklyPage { Drivers, Makers, Nvidia, Software, App }

/// <summary>What the weekly check found, and whether any of it was not told about yet.</summary>
/// <param name="Nvidia">The newer NVIDIA driver's version, if there is one.</param>
/// <param name="Flagged">The installed NVIDIA driver's version, when NVIDIA fixed or withdrew it since.</param>
/// <param name="Page">Where the news is: the first kind with something not told about yet.</param>
/// <param name="Makers">Makers' drivers the catalog has and Windows Update does not offer.</param>
/// <param name="App">The newer version of this app, if there is one.</param>
public sealed record WeeklyNews(int Drivers, string? Nvidia, int Software, bool HasNew, WeeklyPage Page = WeeklyPage.Drivers, string? Flagged = null,
    int Makers = 0, string? App = null)
{
    public string Message => string.Join(", ", new[]
    {
        Drivers > 0 ? L.F("{0} pilote(s) Windows Update", Drivers) : null,
        Makers > 0 ? L.F("{0} pilote(s) de fabricants", Makers) : null,
        Nvidia is not null ? L.F("pilote NVIDIA {0}", Nvidia) : null,
        Flagged is not null ? L.F("pilote NVIDIA {0} installé, à remplacer", Flagged) : null,
        Software > 0 ? L.F("{0} logiciel(s)", Software) : null,
        App is not null ? $"Driver Updater {App}" : null,
    }.OfType<string>());
}

/// <summary>Tells once about each thing found: a driver, an NVIDIA version, a software version, a version of this app.</summary>
public static class WeeklyDigest
{
    public static WeeklyNews Compute(IReadOnlyCollection<string> drivers, IReadOnlySet<string> notifiedDrivers,
        string? nvidia, string? notifiedNvidia,
        IReadOnlyCollection<string> software, IReadOnlySet<string> notifiedSoftware,
        string? flagged = null, string? notifiedFlagged = null,
        IReadOnlyCollection<string>? makers = null, IReadOnlySet<string>? notifiedMakers = null,
        string? app = null, string? notifiedApp = null)
    {
        bool newDrivers = drivers.Any(d => !notifiedDrivers.Contains(d));
        bool newNvidia = nvidia is not null && nvidia != notifiedNvidia;
        bool newSoftware = software.Any(s => !notifiedSoftware.Contains(s));
        bool newFlagged = flagged is not null && flagged != notifiedFlagged;
        bool newMakers = makers?.Any(m => notifiedMakers?.Contains(m) != true) == true;
        bool newApp = app is not null && app != notifiedApp;
        // A driver already told about must not send the click away from the new program it is about.
        var page = newDrivers ? WeeklyPage.Drivers : newMakers ? WeeklyPage.Makers : newNvidia || newFlagged ? WeeklyPage.Nvidia
            : newSoftware || !newApp ? WeeklyPage.Software : WeeklyPage.App;
        return new WeeklyNews(drivers.Count, nvidia, software.Count, newDrivers || newMakers || newNvidia || newSoftware || newFlagged || newApp,
            page, flagged, makers?.Count ?? 0, app);
    }
}
