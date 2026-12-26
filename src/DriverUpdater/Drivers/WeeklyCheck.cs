using System.Windows;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DriverUpdater.Drivers;

/// <summary>
/// The weekly background check: a scheduled task starts the app with <see cref="Argument"/>;
/// it searches quietly and shows a notification only when something is new. Searching
/// needs no administrator rights, so the task runs with the user's own: it cannot be used to
/// gain rights, whatever folder the app sits in.
/// </summary>
public static class WeeklyCheck
{
    public const string Argument = "--check";
    public const string TaskName = "Driver Updater weekly check"; // also in DriverUpdater.Setup\Engine\Machine.cs

    const string StateKey = @"Software\Driver Updater"; // under HKEY_CURRENT_USER
    const string NotifiedValue = "NotifiedUpdates", NotifiedNvidiaValue = "NotifiedNvidia", NotifiedFlaggedValue = "NotifiedFlagged", NotifiedSoftwareValue = "NotifiedSoftware",
        NotifiedMakersValue = "NotifiedMakers", NotifiedAppValue = "NotifiedApp";

    const int TaskCreateOrUpdate = 6, TaskLogonInteractiveToken = 3;
    // Matched on HResult, not on the exception type: late-bound COM turns this code into a
    // FileNotFoundException, not a COMException.
    const int FileNotFound = unchecked((int)0x80070002);

    public static bool IsEnabled(string taskName = TaskName)
    {
        try
        {
            TaskFolder().GetTask(taskName);
            return true;
        }
        catch (Exception e) when (e.HResult == FileNotFound)
        {
            return false;
        }
    }

    public static void Enable(string exePath, string taskName = TaskName) =>
        TaskFolder().RegisterTask(taskName, TaskXml(exePath), TaskCreateOrUpdate, null, null, TaskLogonInteractiveToken, null);

    /// <summary>
    /// If the check is on but points at another copy of the app, moves it here when that copy
    /// is gone, or when this one is the installed copy (in Program Files). Running the portable
    /// zip once must not take the check away from the installed app. Best effort: a task an
    /// older version created with administrator rights cannot be changed from here.
    /// </summary>
    public static void FollowThisCopy(string exePath, string taskName = TaskName)
    {
        try
        {
            dynamic task = TaskFolder().GetTask(taskName);
            string current = task.Definition.Actions[1].Path; // Task Scheduler collections start at 1
            if (string.Equals(current, exePath, StringComparison.OrdinalIgnoreCase)) return;
            bool installedHere = exePath.StartsWith(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\", StringComparison.OrdinalIgnoreCase);
            if (!System.IO.File.Exists(current) || installedHere) Enable(exePath, taskName);
        }
        catch (Exception)
        {
            // No task, or not ours to change: nothing to do.
        }
    }

    public static void Disable(string taskName = TaskName)
    {
        try
        {
            TaskFolder().DeleteTask(taskName, 0);
        }
        catch (Exception e) when (e.HResult == FileNotFound)
        {
        }
    }

    static dynamic TaskFolder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException(L.T("Planificateur de tâches introuvable.")))!;
        service.Connect();
        return service.GetFolder(@"\");
    }

    /// <summary>
    /// Wednesday at noon, or at the next start-up if the PC was off; only for the signed-in
    /// user, so the notification can show on their desktop.
    /// </summary>
    public static string TaskXml(string exePath)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        return new XElement(ns + "Task", new XAttribute("version", "1.2"),
            new XElement(ns + "RegistrationInfo",
                new XElement(ns + "Description", L.T("Cherche chaque semaine les mises à jour de pilotes, NVIDIA et logiciels, et prévient s'il y en a de nouvelles."))),
            new XElement(ns + "Triggers",
                new XElement(ns + "CalendarTrigger",
                    new XElement(ns + "StartBoundary", "2026-01-07T12:00:00"),
                    new XElement(ns + "ScheduleByWeek",
                        new XElement(ns + "DaysOfWeek", new XElement(ns + "Wednesday")),
                        new XElement(ns + "WeeksInterval", 1)))),
            new XElement(ns + "Principals",
                new XElement(ns + "Principal", new XAttribute("id", "Author"),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "LeastPrivilege"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", false),
                new XElement(ns + "StopIfGoingOnBatteries", false),
                new XElement(ns + "StartWhenAvailable", true),
                new XElement(ns + "RunOnlyIfNetworkAvailable", true),
                new XElement(ns + "ExecutionTimeLimit", "PT6H")),
            new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                new XElement(ns + "Exec",
                    new XElement(ns + "Command", exePath),
                    new XElement(ns + "Arguments", Argument)))).ToString();
    }

    public static async Task RunAsync(App app)
    {
        bool notified = false;
        try
        {
            // First: every source leaves out the drivers it names. Offline, the built-in list stands.
            await KnownIssues.LoadAsync();
            var drivers = await Answer(() => WindowsUpdateDrivers.SearchAsync());
            // What the makers' drivers compare with; also says which drivers the user took off.
            var devices = await Answer(() => Task.Run(DriverInventory.Scan));
            foreach (var update in drivers ?? []) update.MarkRolledBack(devices ?? []);

            NvidiaRelease? nvidia = null;
            string? flagged = null; // the installed NVIDIA driver, when NVIDIA fixed or withdrew it since
            Dictionary<string, DriverOffer> fromNvidia = [];
            bool scanned = Settings.WeeklyNvidia && devices is not null; // only then does "no flagged driver" mean something
            if (scanned)
            {
                var cards = devices!.Where(MainWindow.IsNvidia).ToList();
                flagged = cards.Select(d => NvidiaModel.NvidiaVersion(d.Version))
                    .FirstOrDefault(v => v is not null && NvidiaModel.KnownIssue(v) is not null);
                var releases = await Answer(() => NvidiaDrivers.LatestAsync(cards, Tuning.Machine.HasBattery)) ?? [];
                fromNvidia = DriverOffers.From(cards, releases);
                nvidia = cards.Where(d => releases.TryGetValue(d.DeviceId, out var r) && NvidiaModel.IsNewer(r, d) && !d.Refuses(fromNvidia[d.DeviceId].Version))
                    .Select(d => releases[d.DeviceId]).FirstOrDefault();
            }

            // The makers' drivers, as an analysis would show them: not those Windows Update or NVIDIA already
            // offer, nor the graphics card's when the user does not want to hear about NVIDIA's.
            var unreached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var searched = devices?.Where(d => Settings.WeeklyNvidia || !MainWindow.IsNvidia(d)).ToList();
            var makers = searched is null ? null : await Answer(() => DriverCatalog.FindAsync(searched, new Progress<string>(), unreached));
            // By version: the catalog lists one several times, and which of them comes first can change.
            var makerIds = DriverReport.Build(searched ?? [], DriverOffers.From(drivers ?? []), DriverOffers.From(makers ?? []), fromNvidia)
                .Where(r => r.Offer?.Source == DriverOffer.Catalog)
                .Select(r => $"{r.Device.HardwareIds[0]}@{r.Offer!.Version}").ToHashSet();

            var software = Settings.WeeklySoftware && WinGet.IsAvailable ? (await Answer(() => WinGet.ListUpgradesAsync()))?.Updates : null;
            var release = await Answer(() => UpdateCheck.NewerReleaseAsync(typeof(WeeklyCheck).Assembly.GetName().Version!));

            // Optional drivers are only for a known problem: never worth a notification. Nor is one the user took off.
            var driverIds = (drivers ?? []).Where(u => !u.Optional && !u.RolledBack).Select(u => u.UpdateId).ToHashSet();
            var softwareIds = (software ?? []).Select(s => $"{s.Id}@{s.Available}").ToHashSet();
            var notifiedMakers = Notified(NotifiedMakersValue);
            var news = WeeklyDigest.Compute(driverIds, Notified(NotifiedValue), nvidia?.Version, NotifiedText(NotifiedNvidiaValue),
                softwareIds, Notified(NotifiedSoftwareValue), flagged, NotifiedText(NotifiedFlaggedValue),
                makerIds, notifiedMakers, release?.Version.ToString(3), NotifiedText(NotifiedAppValue));
            if (drivers is not null) Save(NotifiedValue, driverIds);
            if (software is not null) Save(NotifiedSoftwareValue, softwareIds);
            // A device the catalog did not answer for: what was told about it stays told.
            if (makers is not null) Save(NotifiedMakersValue, unreached.Count == 0 ? makerIds : makerIds.Union(notifiedMakers));
            if (nvidia is not null) SaveText(NotifiedNvidiaValue, nvidia.Version);
            if (scanned) SaveText(NotifiedFlaggedValue, flagged); // cleared once the driver is replaced: a later bad one is told about again
            if (news.App is not null) SaveText(NotifiedAppValue, news.App);
            if (news.HasNew)
            {
                Notify(app, news, drivers ?? [], makers ?? [], software ?? []);
                notified = true; // the notification ends the app when it closes
            }
        }
        finally
        {
            // Hidden and without a window: nothing else would ever end it.
            if (!notified) app.Shutdown();
        }
    }

    /// <summary>
    /// Each source on its own: one offline or failing must not silence the others. Null is no
    /// answer: what it found last time stays told, or the next check would tell it again.
    /// </summary>
    static async Task<T?> Answer<T>(Func<Task<T>> ask) where T : class?
    {
        try
        {
            return await ask();
        }
        catch (Exception)
        {
            return null;
        }
    }

    static HashSet<string> Notified(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(StateKey);
        return (key?.GetValue(name) as string[] ?? []).ToHashSet();
    }

    static string? NotifiedText(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(StateKey);
        return key?.GetValue(name) as string;
    }

    static void SaveText(string name, string? text)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StateKey);
        if (text is null) key.DeleteValue(name, throwOnMissingValue: false);
        else key.SetValue(name, text, RegistryValueKind.String);
    }

    static void Save(string name, IEnumerable<string> ids)
    {
        using var key = Registry.CurrentUser.CreateSubKey(StateKey);
        key.SetValue(name, ids.ToArray(), RegistryValueKind.MultiString);
    }

    static void Notify(App app, WeeklyNews news, List<DriverUpdate> drivers, List<CatalogDriver> makers, List<SoftwareUpdate> software)
    {
        var icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Information,
            Text = "Driver Updater",
            Visible = true,
        };
        bool opened = false;
        void Open()
        {
            if (opened) return;
            opened = true;
            icon.Dispose();
            // The window already open elsewhere comes to the front instead: it reads the same sources.
            if (!app.ClaimWindow())
            {
                app.Shutdown();
                return;
            }
            app.ShutdownMode = ShutdownMode.OnLastWindowClose;
            var window = new MainWindow();
            window.Show();
            app.FollowWindowsTheme();
            window.ShowWeekly(news.Page, drivers, makers, software);
        }
        icon.BalloonTipClicked += (_, _) => Open();
        icon.MouseClick += (_, _) => Open();
        icon.ShowBalloonTip(0, L.T("Mises à jour disponibles"), news.Message + L.T(". Cliquez pour les voir."), Forms.ToolTipIcon.Info);

        // Nobody clicked: leave quietly rather than sit in the tray until next week.
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromHours(4) };
        timeout.Tick += (_, _) =>
        {
            timeout.Stop();
            if (opened) return;
            icon.Dispose();
            app.Shutdown();
        };
        timeout.Start();
    }
}
