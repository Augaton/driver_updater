using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DriverUpdater.UI;

// "Pilotes" and "Historique" tabs.
public partial class MainWindow
{
    List<DriverUpdate> drivers = [];

    // From the inventory already read, rather than another pass over WMI.
    void ShowProblemDevices()
    {
        var devices = inventory
            .Where(d => d.NeedsAttention && d.Problem != 45) // 45: unplugged right now, not a problem
            .Select(d => new ProblemDevice(d, SystemInfo.ErrorMeaning(d.Problem), DeviceProblems.ActionFor(d.Problem)))
            .ToList();
        ProblemList.ItemsSource = devices;
        ProblemStatus.Text = devices.Count == 0
            ? L.T("Aucun : tous les périphériques fonctionnent.")
            : L.F("{0} périphérique(s) à régler.", devices.Count);
    }

    CrashHistory? crashes;
    Task? crashesRead; // the reading at start-up

    /// <summary>At start-up, then with each analysis: a graphics driver can be restarted without the PC, or this app, stopping.</summary>
    async Task LoadCrashes()
    {
        try
        {
            crashes = await Task.Run(CrashLog.Read);
            ShowCrashes();
        }
        catch (Exception e)
        {
            CrashStatus.Text = L.T("Lecture impossible : ") + Errors.Describe(e);
        }
    }

    void ShowCrashes()
    {
        if (crashes is not null) ShowCrashes(crashes, inventory);
    }

    const int CrashesShown = 10;

    /// <summary>The crashes, the drivers they started with, and the notice on the dashboard while there is one.</summary>
    internal void ShowCrashes(CrashHistory history, IReadOnlyList<DeviceDriver> devices)
    {
        int count = history.Crashes.Count;
        CrashStatus.Text = count == 0
            ? L.F("Aucun depuis le {0:dd/MM} : ni écran bleu, ni pilote graphique redémarré par Windows.", history.Since)
            : L.F("{0} depuis le {1:dd/MM}.", count, history.Since) + (count > CrashesShown ? L.F(" Les {0} derniers :", CrashesShown) : "");
        CrashList.ItemsSource = history.Crashes.Take(CrashesShown).ToList();

        var suspects = CrashSuspects.Find(history, devices, DateTime.Now);
        SuspectList.ItemsSource = suspects;
        SuspectCard.Visibility = CrashNotice.Visibility = suspects.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (suspects.Count > 0) CrashNoticeText.Text = L.F("{0} : {1}", suspects[0].Name, suspects[0].Fact);
    }

    async void OnSuspectRollback(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CrashSuspect suspect }) await RollBack(suspect.Device);
    }

    async void OnProblemAction(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProblemDevice problem }) return;
        if (problem.Action == ProblemAction.DeviceManager)
            OpenShell(Path.Combine(Environment.SystemDirectory, "devmgmt.msc"));
        else
            await FindDriverFor([problem.Device], L.F("Recherche d'un pilote pour {0}…", problem.Device.Name));
    }

    /// <summary>The PC, its BIOS and graphics cards, read once for the dashboard and this tab.</summary>
    async Task LoadHardware()
    {
        try
        {
            var (computer, gpus) = await Task.Run(() => (SystemInfo.Computer(), SystemInfo.Gpus()));
            // The graphics cards have their own page, with their driver.
            HardwareList.ItemsSource = new[] { computer };
            PcTitle.Text = computer.Name;
            var memory = new Microsoft.VisualBasic.Devices.ComputerInfo();
            PcSummary.Text = string.Join("\n", new[]
            {
                computer.Detail + (bios is { Verdict: BiosVerdict.Update } ? L.F(" (version {0} disponible, voir Carte mère)", bios.Version) : ""),
                string.Join(" + ", gpus.Select(g => g.Name)),
                L.F("{0} de mémoire, {1} cœurs logiques", Bytes.Format((long)memory.TotalPhysicalMemory), Environment.ProcessorCount),
            }.Where(part => part.Length > 0));
        }
        catch (Exception e)
        {
            HardwareStatus.Text = PcSummary.Text = L.T("Lecture du matériel impossible : ") + Errors.Describe(e);
        }
    }

    BiosRelease? bios; // the maker's latest, once asked

    async void OnBiosCheck(object sender, RoutedEventArgs e) => await CheckBios();

    /// <summary>
    /// The latest BIOS against the PC's own, with each analysis or on request: never at start-up,
    /// since the maker or Microsoft is told the PC's model. Read-only, so it waits for no other operation.
    /// </summary>
    async Task CheckBios()
    {
        BiosCheckButton.IsEnabled = false;
        BiosStatus.Text = L.T("Recherche du dernier BIOS…");
        try
        {
            bios = await BiosCheck.LatestAsync(await Task.Run(SystemInfo.Bios));
            ShowBios(bios);
            await LoadHardware(); // the dashboard names the version waiting
        }
        catch (Exception e)
        {
            BiosStatus.Text = L.T("Dernier BIOS non vérifié : ") + Errors.Describe(e);
        }
        BiosCheckButton.IsEnabled = true;
    }

    internal void ShowBios(BiosRelease? latest) => BiosStatus.Text = latest switch
    {
        null => L.T("Dernier BIOS introuvable : ni le fabricant ni le catalogue Microsoft ne le donnent à l'appli pour ce modèle. Comparez avec celui du site du fabricant."),
        { FromMicrosoft: true, Verdict: BiosVerdict.UpToDate } =>
            L.F("Rien de plus récent que votre BIOS dans le catalogue Microsoft (dernière version : {0}). Le site du fabricant peut être en avance.", latest),
        { FromMicrosoft: true, Verdict: BiosVerdict.Unclear } =>
            L.F("Dernier BIOS dans le catalogue Microsoft : {0}. L'appli ne sait pas le comparer au vôtre : voyez le site du fabricant.", latest),
        { Verdict: BiosVerdict.UpToDate } => L.F("BIOS à jour. Dernière version publiée : {0}.", latest),
        { Verdict: BiosVerdict.Update } => L.F("Nouveau BIOS disponible : {0}.", latest)
            + (latest.FromMicrosoft ? L.T(" Numéro du catalogue Microsoft : le fabricant peut l'écrire autrement.") : "")
            + L.T("\n\nIl s'installe avec l'outil ou le site du fabricant, pas depuis l'appli. Branchez le PC et ne l'éteignez pas avant la fin : un BIOS ne s'annule pas. Si le disque est chiffré (BitLocker), ayez d'abord votre clé de récupération : aka.ms/myrecoverykey"),
        _ => L.F("Dernière version publiée : {0}. L'appli ne sait pas la comparer à la vôtre : voyez le site du fabricant.", latest),
    };

    async Task LoadHistory()
    {
        try
        {
            var history = await Task.Run(() => WindowsUpdateDrivers.History());
            HistoryGrid.ItemsSource = history;
            HistoryPlaceholder.Text = L.T("Windows Update n'a encore installé aucun pilote.");
            HistoryPlaceholder.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception e)
        {
            HistoryPlaceholder.Text = L.T("Lecture impossible : ") + Errors.Describe(e);
        }
    }

    async void OnRefreshHistory(object sender, RoutedEventArgs e) => await LoadHistory();

    async Task LoadWeeklyCheck()
    {
        try
        {
            // Task Scheduler answers slowly: never on the window's thread while it opens.
            bool enabled = await Task.Run(() =>
            {
                bool on = WeeklyCheck.IsEnabled();
                if (on) WeeklyCheck.FollowThisCopy(Environment.ProcessPath!);
                return on;
            });
            WeeklyCheckBox.IsChecked = enabled;
            WeeklyNvidiaBox.IsEnabled = WeeklySoftwareBox.IsEnabled = enabled;
        }
        catch (Exception e)
        {
            WeeklyCheckBox.IsEnabled = false;
            WeeklyCheckNote.Text = L.T("Planificateur de tâches indisponible : ") + Errors.Describe(e);
        }
    }

    async void OnWeeklyCheckClick(object sender, RoutedEventArgs e)
    {
        bool enable = WeeklyCheckBox.IsChecked == true;
        WeeklyCheckBox.IsEnabled = false; // Task Scheduler answers slowly: not on the window's thread, and one click at a time
        try
        {
            await Task.Run(() =>
            {
                if (enable) WeeklyCheck.Enable(Environment.ProcessPath!);
                else WeeklyCheck.Disable();
            });
            SetStatus(enable
                ? L.T("Vérification activée : chaque mercredi à midi, ou au démarrage suivant si le PC était éteint.")
                : L.T("Vérification hebdomadaire désactivée."));
        }
        catch (Exception ex)
        {
            WeeklyCheckBox.IsChecked = !enable;
            SetStatus(L.T("Erreur : ") + Errors.Describe(ex));
        }
        WeeklyCheckBox.IsEnabled = true;
        WeeklyNvidiaBox.IsEnabled = WeeklySoftwareBox.IsEnabled = WeeklyCheckBox.IsChecked == true;
    }

    async void OnSearch(object sender, RoutedEventArgs e) =>
        await RunBusy(Lane.Drivers, L.T("Recherche sur Windows Update, cela peut prendre quelques minutes…"), async stop =>
        {
            var found = await WindowsUpdateDrivers.SearchAsync(stop);
            await ShowUpdates(found);
            return drivers.Count == 0 ? L.T("Vos pilotes sont à jour.") : L.F("{0} mise(s) à jour trouvée(s).", drivers.Count);
        });

    /// <summary>Shows updates found here or by the weekly check, with the driver each one would replace.</summary>
    public async Task ShowUpdates(List<DriverUpdate> found, string? status = null)
    {
        var devices = inventory.Count > 0 ? inventory : await LoadInventory();
        var installed = InstalledDrivers.ByHardwareId(devices);
        foreach (var driver in found)
        {
            if (driver.HardwareId is { } id && installed.TryGetValue(id, out var match))
                driver.Installed = match.ToString();
            driver.MarkRolledBack(devices);
        }
        drivers = found;
        DriverGrid.ItemsSource = drivers;
        DriverPlaceholder.Text = L.T("Aucune mise à jour de pilote disponible.");
        DriverPlaceholder.Visibility = drivers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
        if (status is not null) SetStatus(status);
    }

    /// <summary>
    /// The question before an install. With firmware in it, the question says what cannot be undone;
    /// on battery it is not even asked: a PC that dies while its BIOS is written may never start again.
    /// </summary>
    bool ConfirmInstall(string question, int firmware)
    {
        if (firmware == 0) return Ask(question) == MessageBoxResult.Yes;
        if (Machine.OnBattery)
        {
            MessageBox.Show(this, L.T("Le PC est sur batterie. Branchez-le pour installer un firmware : une coupure pendant son écriture peut l'empêcher de démarrer.\n\nPour installer seulement les pilotes, décochez le firmware."),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return Ask(question + L.F("\n\nATTENTION : {0} firmware(s) dans la sélection (BIOS ou composant). Ni le point de restauration ni « Revenir au pilote précédent » n'annulent un firmware.", firmware)
            + L.T("\n\nLaissez le PC branché et ne l'éteignez pas, même si le redémarrage est long. Si le disque est chiffré (BitLocker), ayez d'abord votre clé de récupération : aka.ms/myrecoverykey"),
            MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    async void OnInstall(object sender, RoutedEventArgs e)
    {
        var selected = drivers.Where(d => d.Selected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L.T("Cochez au moins un pilote."));
            return;
        }
        if (!ConfirmInstall(L.F("Installer {0} pilote(s) ?\n\nUn point de restauration système sera créé avant.", selected.Count), selected.Count(d => d.IsFirmware)))
            return;

        await RunBusy(Lane.Drivers, L.T("En attente de l'autorisation administrateur…"), async () =>
        {
            var report = await RunAdminAsync<InstallReport>(AdminCommand.Install, selected.Select(d => d.UpdateId).ToArray());
            if (report.Cancelled) return L.T("Installation annulée.");

            var installed = report.Results.Where(r => r.Succeeded).Select(r => r.UpdateId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var r in report.Results.Where(r => r.Succeeded)) Journal.Add(Journal.Drivers, L.F("{0} : {1}", r.Title, L.T("installé")));
            await ForgetInstalled(installed);
            await LoadHistory();

            bool rebootRequired = report.Results.Any(r => r.RebootRequired);
            var lines = report.Results.Select(r => r.Succeeded ? "✔ " + r.Title : $"✘ {r.Title} ({r.Detail})");
            var text = report.RestorePoint + "\n\n" + string.Join("\n", lines);
            if (rebootRequired) text += L.T("\n\nRedémarrez l'ordinateur pour terminer l'installation.") + OnceTheOtherEnds(Lane.Drivers);
            MessageBox.Show(this, text, L.T("Résultat de l'installation"), MessageBoxButton.OK, MessageBoxImage.Information);

            return L.F("{0} pilote(s) sur {1} installé(s).", installed.Count, selected.Count) + (rebootRequired ? L.T(" Redémarrage requis.") : "");
        });
    }

    async void OnHide(object sender, RoutedEventArgs e)
    {
        var selected = drivers.Where(d => d.Selected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L.T("Cochez au moins un pilote."));
            return;
        }
        if (Ask(L.F("Masquer {0} pilote(s) ?\n\nWindows Update ne le(s) proposera plus, ici comme dans les Paramètres. ", selected.Count) +
                L.T("« Réafficher les pilotes masqués » les fait revenir.")) != MessageBoxResult.Yes)
            return;

        await RunBusy(Lane.Drivers, L.T("En attente de l'autorisation administrateur…"), async () =>
        {
            var hidden = (await RunAdminAsync<List<string>>(AdminCommand.Hide, selected.Select(d => d.UpdateId).ToArray()))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // All of them leave the lists: those not hidden are no longer offered at all.
            await ForgetInstalled(selected.Select(d => d.UpdateId).ToHashSet(StringComparer.OrdinalIgnoreCase), rescan: false);
            foreach (var d in selected.Where(d => hidden.Contains(d.UpdateId)))
                Journal.Add(Journal.Drivers, L.F("{0} : {1}", d.Title, L.T("masqué dans Windows Update")));
            return hidden.Count == selected.Count
                ? L.F("{0} pilote(s) masqué(s).", hidden.Count)
                : L.F("{0} pilote(s) masqué(s) ; {1} n'étai(en)t plus proposé(s) par Windows Update.", hidden.Count, selected.Count - hidden.Count);
        });
    }

    async void OnUnhide(object sender, RoutedEventArgs e) =>
        await RunBusy(Lane.Drivers, L.T("En attente de l'autorisation administrateur…"), async () =>
        {
            int count = await RunAdminAsync<int>(AdminCommand.Unhide);
            if (count > 0) Journal.Add(Journal.Drivers, L.F("{0} pilote(s) réaffiché(s) dans Windows Update.", count));
            return count == 0 ? L.T("Aucun pilote masqué.") : L.F("{0} pilote(s) réaffiché(s) : relancez la recherche pour le(s) voir.", count);
        });
}
