using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace DriverUpdater.UI;

/// <summary>
/// What an operation works on. Two run at the same time when they share none of it: drivers and
/// software do not wait for each other. All the rest (cleaning, repairing, measuring, settings)
/// runs alone, since it touches or measures what an installer is using.
/// </summary>
[Flags]
enum Lane { None = 0, Drivers = 1, Software = 2, Alone = Drivers | Software }

/// <summary>
/// The main window. It runs without administrator rights. One page per feature, reached from
/// the menu tree (MainWindow.Nav.cs); each area's actions live in their own partial file
/// (MainWindow.Home.cs, .Drivers.cs, .Catalog.cs, .Inventory.cs, .Games.cs, .Tuning.cs,
/// .Software.cs, .Startup.cs, .Performance.cs, .Health.cs).
/// </summary>
public partial class MainWindow : Window
{
    readonly List<string> log = [];
    Lane busy; // what the running operations work on
    int adminRuns; // administrator helpers still running
    AppRelease? newerRelease;

    public MainWindow()
    {
        InitializeComponent();
        RestorePlacement();
        CenterTableText(this);
        // The gauges draw themselves with the palette's colors: after a change of theme, again.
        App.ThemeChanged += RedrawGauges;
        Closed += (_, _) => App.ThemeChanged -= RedrawGauges;
        Translator.Translate(this); // before the menu copies the pages' titles
        VersionText.Text = $"version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        BuildNav();
        ShowPinned();
        Loaded += async (_, _) =>
        {
            ShowLastScan();
            // The inventory too: new devices are spotted by comparing with it. All of it off the
            // window's thread, so the window answers from the first moment.
            await Task.WhenAll(LoadWeeklyCheck(), StartDeviceWatch(), LoadHardware(), LoadInventory(), CheckForUpdate(), CheckLocalTiles(), KnownIssues.LoadAsync(),
                crashesRead ??= LoadCrashes());
        };
    }

    /// <summary>
    /// Everything the app reads locally, without the network or administrator rights: lets the
    /// screenshot test show each section with real content.
    /// </summary>
    internal async Task LoadLocalData()
    {
        await Task.WhenAll(LoadHardware(), LoadInventory(), LoadStartup(), LoadPrograms(), LoadDisks(), LoadBatteries(), LoadHistory(),
            LoadTuning(), LoadSecurity(askWindowsUpdate: false), crashesRead ??= LoadCrashes());
        report = DriverReport.Build(inventory, [], new Dictionary<string, DriverOffer>());
        ShowReport();
        LoadSettings();
        await LoadGames();
    }

    readonly HashSet<TabItem> openedTabs = [];

    // Each page reads the system only when first opened: WMI, Windows Update and the registry
    // are slow to query, and most visits use one or two pages.
    async void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        // Lists inside the pages raise SelectionChanged too, and it bubbles up here.
        if (e.OriginalSource != Tabs || Tabs.SelectedItem is not TabItem tab) return;
        ShowInNav(tab);
        if (tab == JournalTab) await ShowJournal(); // changes come from every page: read again each time
        if (tab == RestoreTab) ShowRestoreProtection(); // the "Faux boosts" page can change it
        if (tab == CleanupTab) await ShowRecycleBin(); // files are deleted all the time
        if (!openedTabs.Add(tab)) return;
        if (tab == DisksTab) await Task.WhenAll(LoadDisks(), LoadBatteries());
        else if (tab == SecurityTab) await (fullSecurity ??= LoadSecurity(askWindowsUpdate: true));
        else if ((tab == InventoryTab || tab == ProblemsTab) && inventory.Count == 0) await LoadInventory();
        else if (tab == GpuTab) await LoadGpus();
        else if (tab == ComponentsTab) SetStatus(await CheckComponents());
        else if (tab == GameTipsTab) await LoadGameTips();
        else if (tab == TuningTab) await LoadTuning();
        else if (tab == PrivacyTab || tab == CleanupTab || tab == FakeBoostsTab) await LoadTweaks();
        else if (tab == HistoryTab) await LoadHistory();
        else if (tab == StartupTab) await LoadStartup();
        else if (tab == ProgramsTab) await LoadPrograms();
        else if (tab == SettingsTab) LoadSettings();
    }

    async Task CheckForUpdate()
    {
        try
        {
            var current = typeof(MainWindow).Assembly.GetName().Version!;
            if (await UpdateCheck.NewerReleaseAsync(current) is not { } release) return;
            UpdateBannerText.Text = L.F("La version {0} de Driver Updater est disponible.", release.Version.ToString(3));
            UpdateBannerButton.Tag = release.Url;
            UpdateInstallButton.Visibility = release.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            newerRelease = release;
            UpdateBanner.Visibility = Visibility.Visible;
        }
        catch (Exception)
        {
            // Offline or GitHub unreachable: simply no banner.
        }
    }

    /// <summary>
    /// Downloads the new installer, checks it against the release's SHA-256 list, starts it and
    /// closes the app so the installer can replace it.
    /// </summary>
    async void OnInstallAppUpdate(object sender, RoutedEventArgs e)
    {
        if (newerRelease is not { CanInstall: true } release) return;
        if (Ask(L.F("Installer la version {0} ?\n\nL'installateur est téléchargé depuis la page GitHub du projet, ", release.Version.ToString(3)) +
                L.T("vérifié, puis lancé ; l'application se ferme pour qu'il la remplace.")) != MessageBoxResult.Yes)
            return;
        await RunBusy(L.T("Téléchargement de la mise à jour…"), async () =>
        {
            var current = typeof(MainWindow).Assembly.GetName().Version!;
            using var installer = await UpdateCheck.DownloadInstallerAsync(release, current, new Progress<string>(SetStatus));
            try
            {
                installer.Start();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return L.T("Mise à jour annulée.");
            }
            busy = Lane.None; // closing would ask whether to interrupt an operation: this very one, which is done
            Application.Current.Shutdown();
            return L.T("Installation de la mise à jour…");
        });
    }

    async void OnCopyDiagnostics(object sender, RoutedEventArgs e)
    {
        var lines = log.ToList();
        SetStatus(L.T("Préparation du diagnostic…"));
        var report = await Task.Run(() => Diagnostics.Build(lines));
        try
        {
            Clipboard.SetText(report);
            SetStatus(L.T("Diagnostic copié : collez-le avec Ctrl+V. Relisez-le avant de le partager."));
        }
        catch (Exception ex)
        {
            // Another program can hold the clipboard for a moment.
            SetStatus(L.T("Presse-papiers occupé, réessayez : ") + Errors.Describe(ex));
        }
    }

    void OnOpenLink(object sender, RoutedEventArgs e) => OpenShell((string)((Button)sender).Tag);

    /// <summary>Opens a page or a Windows setting; a refusal (blocked by policy, no handler) is said in the status bar, not thrown.</summary>
    void OpenShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            SetStatus(L.T("Impossible d'ouvrir : ") + Errors.Describe(e));
        }
    }

    void OnOpenSetting(object sender, RoutedEventArgs e)
    {
        var target = (string)((Button)sender).Tag;
        // A bare file name would also be looked up in the current folder, where anyone could
        // drop a fake rstrui.exe.
        if (!target.StartsWith("ms-settings:", StringComparison.Ordinal) && !target.StartsWith("windowsdefender:", StringComparison.Ordinal))
            target = Path.Combine(Environment.SystemDirectory, target);
        OpenShell(target);
    }

    void RedrawGauges()
    {
        foreach (var gauge in new[] { CpuGauge, MemoryGauge, DiskGauge, GpuGauge }) gauge.InvalidateVisual();
    }

    /// <summary>
    /// Every table's text columns centered on the row's height (App.xaml, CellText), so the text
    /// sits level with the check box or state beside it. Columns with a style of their own build
    /// on the same one in the XAML. All the tables are in the logical tree, shown or not.
    /// </summary>
    static void CenterTableText(DependencyObject node)
    {
        if (node is DataGrid grid)
            foreach (var column in grid.Columns.OfType<DataGridTextColumn>())
                if (column.ReadLocalValue(DataGridBoundColumn.ElementStyleProperty) == DependencyProperty.UnsetValue)
                    column.ElementStyle = (Style)grid.FindResource("CellText");
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            CenterTableText(child);
    }

    /// <summary>
    /// Where the window was left, if that is still on a screen; otherwise centred, and never
    /// larger than the screen: a laptop at 150 % has fewer than 700 units of height.
    /// </summary>
    void RestorePlacement()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width);
        MinHeight = Math.Min(MinHeight, area.Height);
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // Its title bar must be on a screen, or it could not be moved: a screen unplugged since, for one.
        if (Settings.Window is { } saved && screens.Contains(new Point(saved.Left + 60, saved.Top + 16)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top) = (saved.Left, saved.Top);
            Width = Math.Clamp(saved.Width, MinWidth, Math.Max(MinWidth, screens.Width));
            Height = Math.Clamp(saved.Height, MinHeight, Math.Max(MinHeight, screens.Height));
            if (saved.Maximized) WindowState = WindowState.Maximized;
        }
        else
        {
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
        }
    }

    void SavePlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (!bounds.IsEmpty) Settings.Window = new(bounds.Left, bounds.Top, bounds.Width, bounds.Height, WindowState == WindowState.Maximized);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // The administrator helper reports here: closing now would cut it off mid-task. It may
        // also hang (a stuck DISM or Windows Update): the user decides.
        if (adminRuns > 0 && Ask(L.T("Une opération administrateur est en cours. Fermer quand même ?\n\n") +
                                 L.T("Elle sera interrompue là où elle en est."), MessageBoxImage.Warning) != MessageBoxResult.Yes)
            e.Cancel = true;
        // The others too: an update winget is still running would finish without reaching the journal.
        else if (adminRuns == 0 && busy != Lane.None && Ask(L.T("Une opération est en cours. Fermer quand même ?\n\n") +
                                               L.T("Ce qui est déjà fait le reste ; la suite n'aura pas lieu, ou pas dans le journal."),
                     MessageBoxImage.Warning) != MessageBoxResult.Yes)
            e.Cancel = true;
        if (!e.Cancel) SavePlacement();
        base.OnClosing(e);
    }

    /// <summary>Runs one administrator action; Windows asks the user first.</summary>
    async Task<T> RunAdminAsync<T>(string command, params string[] args)
    {
        adminRuns++;
        try
        {
            return await Elevation.RunAsync<T>(command, args, new Progress<string>(SetStatus),
                question => Ask(question, MessageBoxImage.Warning) == MessageBoxResult.Yes);
        }
        finally
        {
            adminRuns--;
        }
    }

    bool IsFree(Lane lane) => (busy & lane) == Lane.None;

    /// <summary>An operation that runs alone.</summary>
    Task RunBusy(string message, Func<Task<string>> work) => RunBusy(Lane.Alone, message, work);

    Task RunBusy(string message, Func<CancellationToken, Task<string>> work) => RunBusy(Lane.Alone, message, work);

    internal Task RunBusy(Lane lane, string message, Func<Task<string>> work) => RunBusy(lane, message, _ => work(), canStop: false);

    /// <summary>The same, with "Arrêter" in the status bar: <paramref name="work"/> stops where its token says.</summary>
    internal Task RunBusy(Lane lane, string message, Func<CancellationToken, Task<string>> work) => RunBusy(lane, message, work, canStop: true);

    async Task RunBusy(Lane lane, string message, Func<CancellationToken, Task<string>> work, bool canStop)
    {
        if (!IsFree(lane))
        {
            SetStatus(L.T("Une opération est déjà en cours : patientez qu'elle se termine."));
            return;
        }
        // Nothing else runs: the results still shown are old ones, not to be read as this operation's.
        if (busy == Lane.None) MainLine.Visibility = SoftwareLine.Visibility = Visibility.Collapsed;
        busy |= lane;
        using var stop = new CancellationTokenSource();
        var (stopButton, bar) = lane == Lane.Software ? (SoftwareStopButton, SoftwareBar) : (StopButton, BusyBar);
        stopButton.Tag = stop;
        stopButton.IsEnabled = true;
        stopButton.Visibility = canStop ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
        bar.Visibility = Visibility.Visible;
        SetStatus(message, lane);
        try
        {
            SetStatus(await work(stop.Token), lane);
        }
        catch (OperationCanceledException e)
        {
            SetStatus(stop.IsCancellationRequested ? L.T("Arrêté.") : e.Message, lane);
        }
        catch (Exception e)
        {
            Diagnostics.Remember(e); // where it came from, for a bug report
            SetStatus(L.T("Erreur : ") + Errors.Describe(e), lane);
        }
        finally
        {
            busy &= ~lane;
            stopButton.Tag = null;
            stopButton.Visibility = Visibility.Collapsed;
            bar.Visibility = Visibility.Collapsed;
            bar.IsIndeterminate = true;
            UpdateButtons();
        }
    }

    void OnStopBusy(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        (button.Tag as CancellationTokenSource)?.Cancel();
        button.IsEnabled = false;
        SetStatus(L.T("Arrêt demandé…"), button == SoftwareStopButton ? Lane.Software : Lane.Drivers);
    }

    /// <summary>Goes after "redémarrez" while another operation runs: a restart would cut its installer off halfway.</summary>
    string OnceTheOtherEnds(Lane mine) => (busy & ~mine) == Lane.None ? "" : L.T(" Attendez d'abord la fin de l'autre opération en cours.");

    void UpdateButtons()
    {
        // Each button waits only for the operations its own could collide with.
        bool driversFree = IsFree(Lane.Drivers), softwareFree = IsFree(Lane.Software), allFree = IsFree(Lane.Alone);
        foreach (var button in new[]
                 {
                     SearchButton, UnhideButton, BackupButton, RestoreBackupButton, SearchCatalogButton, UnhideCatalogButton, ScanButton,
                     RefreshInventoryButton, StoreScanButton, DeviceBannerButton, GpuCheckButton, RollbackButton,
                 })
            button.IsEnabled = driversFree;
        foreach (var button in new[]
                 {
                     SearchSoftwareButton, UnpinSoftwareButton, UninstallButton, FindLeftoversButton, RecycleButton, ComponentsCheckButton,
                 })
            button.IsEnabled = softwareFree;
        foreach (var button in new[]
                 {
                     HealthDetailsButton, ScanTempButton, CleanWindowsTempButton, CleanLeftoversButton, SfcButton, RepairWindowsButton, DismCleanupButton,
                     RefreshStartupButton, BootReportButton, MeasureButton, MeasureGameButton, TuneAllButton, TuningRefreshButton,
                     PrivacyAllButton, FakeBoostsScanButton, FakeBoostsAllButton, RestorePointsButton, CreateRestorePointButton, UpdateInstallButton,
                 })
            button.IsEnabled = allFree;
        StoreDeleteButton.IsEnabled = driversFree && storeChoices.Any(c => c.Selected);
        UpdateAllButton.IsEnabled = driversFree && report.Any(r => r.Selected && r.CanInstall);
        ShowNavBadges();
        GpuInstallButton.IsEnabled = driversFree && gpuRows.Any(r => r.Newer is not null);
        ComponentsInstallButton.IsEnabled = softwareFree && componentRows.Any(r => r.CanInstall);
        InstallCatalogButton.IsEnabled = HideCatalogButton.IsEnabled = driversFree && catalogDrivers.Count > 0;
        InstallButton.IsEnabled = HideButton.IsEnabled = driversFree && drivers.Count > 0;
        UpgradeSoftwareButton.IsEnabled = PinSoftwareButton.IsEnabled = softwareFree && software.Count > 0;
        CleanTempButton.IsEnabled = allFree && tempScan is { Files.Count: > 0 };
        EmptyRecycleButton.IsEnabled = allFree && recycleItems > 0;
    }

    void SetStatus(string text) => SetStatus(text, Lane.Alone);

    /// <summary>The software operations have a line of their own: they do not write over the drivers' progress.</summary>
    void SetStatus(string text, Lane lane)
    {
        var (line, status) = lane == Lane.Software ? (SoftwareLine, SoftwareStatusText) : (MainLine, StatusText);
        line.Visibility = Visibility.Visible;
        status.Text = text;
        status.ToolTip = text; // one line in the bar: a long error is read whole here
        log.Add($"{DateTime.Now:HH:mm:ss} {text}");
        if (log.Count > 200) log.RemoveAt(0);
        UIElementAutomationPeer.CreatePeerForElement(status)
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    MessageBoxResult Ask(string text, MessageBoxImage icon = MessageBoxImage.Question) =>
        MessageBox.Show(this, text, Title, MessageBoxButton.YesNo, icon);
}
