namespace DriverUpdater.Drivers;

public sealed class DriverUpdate
{
    /// <summary>The Windows Update <c>IUpdate</c> COM object, handed back to install it.</summary>
    public required object Com { get; init; }
    public required string Title { get; init; }
    public required string UpdateId { get; init; }
    public string? HardwareId { get; init; }
    public DateTime? Date { get; init; }
    public long Size { get; init; }

    /// <summary>
    /// Optional ("browse only") drivers are ones Microsoft does not push automatically:
    /// only worth installing to fix a known problem.
    /// </summary>
    public bool Optional { get; init; }

    /// <summary>A BIOS or a part's firmware, see <see cref="Firmware"/>: never ticked, and only installed on mains power.</summary>
    public bool IsFirmware { get; init; }

    public bool Selected { get; set; }

    /// <summary>The driver this update would replace, filled in after the search.</summary>
    public string Installed { get; set; } = "—";

    /// <summary>
    /// Taken off this PC with "Revenir au pilote précédent": still listed, since hiding it here keeps
    /// Windows from putting it back by itself, but never ticked. Known after <see cref="MarkRolledBack"/>.
    /// </summary>
    public bool RolledBack { get; private set; }

    public void MarkRolledBack(IEnumerable<DeviceDriver> devices)
    {
        RolledBack = InstalledDrivers.Refused(devices, HardwareId, Catalog.VersionOf("", Title));
        if (RolledBack) Selected = false;
    }

    public string Kind => RolledBack ? L.T("Déjà retiré") : IsFirmware ? L.T("Firmware") : Optional ? L.T("Facultatif") : L.T("Recommandé");
    public string SizeText => Size > 0 ? Bytes.Format(Size) : "—";
}

public sealed record InstallOutcome(DriverUpdate Driver, bool Succeeded, string Detail, bool RebootRequired);

public sealed record HistoryEntry(DateTime Date, string Title, string Result, string Via);

/// <summary>
/// Driver updates through the Windows Update Agent COM API, late-bound with
/// <c>dynamic</c> so no interop assembly is needed.
/// </summary>
public static class WindowsUpdateDrivers
{
    // ssWindowsUpdate: ask Microsoft directly, even on a PC pointed at a WSUS server
    // (WSUS servers rarely carry drivers).
    const int ServerWindowsUpdate = 2;
    const int ResultSucceeded = 2, ResultSucceededWithErrors = 3;

    static readonly Lazy<dynamic> Session = new(() =>
    {
        dynamic session = Create("Microsoft.Update.Session");
        session.ClientApplicationID = ClientName;
        return session;
    });

    /// <summary>The driver updates Windows Update offers, minus NVIDIA drivers NVIDIA fixed or withdrew since.</summary>
    public static List<DriverUpdate> Search() =>
        Find("IsInstalled=0 and Type='Driver' and IsHidden=0").Where(u => !IsFlagged(u)).ToList();

    /// <summary>An update for an NVIDIA card whose version, read from its title, is a known-bad one.</summary>
    public static bool IsFlagged(DriverUpdate update) =>
        update.HardwareId is { } id && NvidiaModel.KnownIssue([id], Catalog.VersionOf("", update.Title)) is not null;

    /// <summary>A search still stuck is left to finish on its own after this long.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    static readonly Lock searching = new();
    static Task<List<DriverUpdate>>? search;

    /// <summary>
    /// <see cref="Search"/> off the caller's thread, given up after <see cref="Limit"/> or when
    /// <paramref name="cancel"/> asks. The search itself cannot be stopped, and Windows runs one
    /// at a time: while one is still going, callers wait for it rather than queue a second.
    /// </summary>
    public static async Task<List<DriverUpdate>> SearchAsync(CancellationToken cancel = default)
    {
        Task<List<DriverUpdate>> running;
        lock (searching)
            running = search is { IsCompleted: false } ? search : search = Task.Run(Search);
        try
        {
            return await running.WaitAsync(Limit, cancel);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException(L.F("Windows Update n'a pas répondu en {0} minutes.", Limit.TotalMinutes));
        }
    }

    /// <summary>
    /// The updates with these IDs, as the administrator helper finds them again: COM objects
    /// cannot cross from the window's process. IDs must come from <see cref="AdminCommand"/>,
    /// which lets only GUIDs into this search string.
    /// </summary>
    public static List<DriverUpdate> FindByIds(IEnumerable<string> ids) =>
        Find(string.Join(" or ", ids.Select(id => $"UpdateID='{id}'")));

    static List<DriverUpdate> Find(string criteria)
    {
        dynamic updates = Searcher().Search(criteria).Updates;

        var list = new List<DriverUpdate>();
        int count = updates.Count;
        for (int i = 0; i < count; i++)
        {
            dynamic update = updates[i];
            bool optional = update.BrowseOnly;
            bool firmware = Firmware.Is((string?)update.DriverClass, (string?)update.DriverHardwareID);
            list.Add(new DriverUpdate
            {
                Com = update,
                Title = update.Title,
                UpdateId = update.Identity.UpdateID,
                HardwareId = update.DriverHardwareID,
                Date = update.DriverVerDate,
                Size = Convert.ToInt64(update.MaxDownloadSize),
                Optional = optional,
                IsFirmware = firmware,
                Selected = !optional && !firmware,
            });
        }
        return list;
    }

    /// <summary>
    /// Downloads and installs one driver. One at a time, so the UI can show real progress
    /// and one failure does not stop the others.
    /// </summary>
    public static InstallOutcome Install(DriverUpdate driver)
    {
        // Asked again here, where it installs: the charger may have been pulled since the window looked.
        if (driver.IsFirmware && Machine.OnBattery)
            return new(driver, false, L.T("firmware non installé : le PC est sur batterie"), false);
        try
        {
            dynamic update = driver.Com;
            if (!update.EulaAccepted) update.AcceptEula();
            dynamic collection = Create("Microsoft.Update.UpdateColl");
            collection.Add(update);

            dynamic downloader = Session.Value.CreateUpdateDownloader();
            downloader.Updates = collection;
            dynamic download = downloader.Download();
            if (!update.IsDownloaded)
                return new(driver, false, L.F("téléchargement échoué, 0x{0:X8}", (int)download.HResult), false);

            dynamic installer = Session.Value.CreateUpdateInstaller();
            installer.Updates = collection;
            dynamic result = installer.Install();
            int code = result.ResultCode;
            bool ok = code is ResultSucceeded or ResultSucceededWithErrors;
            return new(driver, ok, ok ? "" : $"code {code}, 0x{(int)result.HResult:X8}", (bool)result.RebootRequired);
        }
        catch (Exception e)
        {
            // Late-bound COM maps an error code to any .NET exception type (COMException,
            // UnauthorizedAccessException…): report it, and let the next driver go ahead.
            return new(driver, false, $"{e.Message} (0x{e.HResult:X8})", false);
        }
    }

    /// <summary>Windows updates (not drivers) waiting to be installed, as the security check counts them.</summary>
    public static int CountPendingSoftware()
    {
        // Settings' own count: no optional "browse only" updates (previews, feature updates),
        // asked of the server the PC is set to use (a company's own, if any).
        dynamic searcher = Session.Value.CreateUpdateSearcher();
        return (int)searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0 and BrowseOnly=0").Updates.Count;
    }

    /// <summary>Stops offering this driver, here and in Windows Update settings.</summary>
    public static void Hide(DriverUpdate driver)
    {
        dynamic update = driver.Com;
        update.IsHidden = true;
    }

    /// <summary>Offers every hidden driver again; returns how many there were.</summary>
    public static int UnhideAll()
    {
        dynamic updates = Searcher().Search("IsInstalled=0 and Type='Driver' and IsHidden=1").Updates;
        int count = updates.Count;
        for (int i = 0; i < count; i++)
            updates[i].IsHidden = false;
        return count;
    }

    // The "Drivers" update classification of Windows Update.
    const string DriversClassification = "ebfc1fc5-71a4-4f7b-9aca-3b9a503104a0";
    const string ClientName = "Driver Updater";

    /// <summary>
    /// Driver installs Windows Update remembers, newest first, whoever started them: up to
    /// <paramref name="max"/>. The history holds every kind of update, so it is read page by page
    /// until that many drivers are found; within its last 5,000 entries, a few years of it.
    /// </summary>
    public static List<HistoryEntry> History(int max = 300)
    {
        object searcher = Session.Value.CreateUpdateSearcher();
        int total = Math.Min((int)((dynamic)searcher).GetTotalHistoryCount(), 5000);
        return HistoryPages.Collect(total, 250, max, (start, count) => HistoryPage(searcher, start, count));
    }

    static List<HistoryEntry?> HistoryPage(dynamic searcher, int start, int count)
    {
        dynamic entries = searcher.QueryHistory(start, count);
        var page = new List<HistoryEntry?>();
        int read = entries.Count;
        for (int i = 0; i < read; i++) page.Add(DriverInstall((object)entries[i]));
        return page;
    }

    /// <summary>A driver install as the history page shows it; null for anything else.</summary>
    static HistoryEntry? DriverInstall(dynamic entry)
    {
        const int OperationInstall = 1;
        if ((int)entry.Operation != OperationInstall) return null;
        bool ours = (entry.ClientApplicationID as string) == ClientName;
        if (!ours && !IsDriver(entry)) return null;
        int code = entry.ResultCode;
        return new HistoryEntry(
            ((DateTime)entry.Date).ToLocalTime(),
            (string)entry.Title,
            code switch
            {
                ResultSucceeded => L.T("Réussi"),
                ResultSucceededWithErrors => L.T("Réussi avec erreurs"),
                5 => L.T("Annulé"),
                _ => L.F("Échec (0x{0:X8})", (int)entry.HResult),
            },
            ours ? ClientName : "Windows Update");
    }

    static bool IsDriver(dynamic entry)
    {
        try
        {
            dynamic categories = entry.Categories;
            int count = categories.Count;
            for (int i = 0; i < count; i++)
                if (string.Equals((string)categories[i].CategoryID, DriversClassification, StringComparison.OrdinalIgnoreCase))
                    return true;
        }
        catch (Exception)
        {
            // Older entries may carry no categories: not identifiable as a driver.
        }
        return false;
    }

    static dynamic Searcher()
    {
        dynamic searcher = Session.Value.CreateUpdateSearcher();
        searcher.ServerSelection = ServerWindowsUpdate;
        return searcher;
    }

    static dynamic Create(string progId) =>
        Activator.CreateInstance(
            Type.GetTypeFromProgID(progId)
            ?? throw new InvalidOperationException(L.F("Composant Windows Update introuvable ({0}).", progId)))!;
}
