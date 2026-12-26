using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace DriverUpdater.UI;

// "Logiciels" tab: updates through winget, installed programs, uninstalling and leftovers.
public partial class MainWindow
{
    List<SoftwareUpdate> software = [];
    List<InstalledProgram> programs = [];
    List<Leftover> leftovers = [];
    InstalledProgram? uninstalled; // the last program uninstalled here, whose leftovers we look for

    async void OnSearchSoftware(object sender, RoutedEventArgs e) =>
        await RunBusy(Lane.Software, L.T("Recherche des mises à jour de logiciels…"), async stop =>
        {
            if (!WinGet.IsAvailable)
                return L.T("winget est introuvable : installez « Programme d'installation d'application » depuis le Microsoft Store.");
            var found = await SoftwareUpgrades(fresh: true, stop);
            ShowSoftware(found);
            return (software.Count == 0 ? L.T("Vos logiciels sont à jour.") : L.F("{0} logiciel(s) à mettre à jour.", software.Count))
                   + (found.Unreadable > 0 ? " " + SoftwareNote.Text : "");
        });

    Task<UpgradeList>? upgrades;
    DateTime upgradesAt;

    /// <summary>
    /// What winget can update. It takes several seconds, and the dashboard and the game
    /// components ask for the same list: one run serves both for two minutes. A search the
    /// user asks for, or an update just done, always asks again.
    /// </summary>
    Task<UpgradeList> SoftwareUpgrades(bool fresh = false, CancellationToken stop = default)
    {
        if (fresh || upgrades is null || upgrades.IsFaulted || upgrades.IsCanceled || DateTime.UtcNow - upgradesAt > TimeSpan.FromMinutes(2))
        {
            upgrades = WinGet.ListUpgradesAsync(stop);
            upgradesAt = DateTime.UtcNow;
        }
        return upgrades;
    }

    void ShowSoftware(UpgradeList found)
    {
        SoftwareNote.Text = L.F("winget a coupé le nom de {0} autre(s) logiciel(s) à mettre à jour, impossible(s) à désigner d'ici. « winget upgrade », dans un terminal assez large, montre les noms en entier.", found.Unreadable);
        SoftwareNote.Visibility = found.Unreadable > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowSoftware(found.Updates);
    }

    void ShowSoftware(List<SoftwareUpdate> list)
    {
        software = list;
        ShowSoftwareTile();
        SoftwareGrid.ItemsSource = software;
        SoftwarePlaceholder.Text = L.T("Aucun logiciel à mettre à jour.");
        SoftwarePlaceholder.Visibility = software.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowPinned();
        UpdateButtons();
    }

    /// <summary>Updated or pinned, they leave the list. Found by ID: an analysis may have read the list again meanwhile.</summary>
    void ForgetSoftware(IEnumerable<SoftwareUpdate> gone)
    {
        var ids = gone.Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ShowSoftware(software.Where(s => !ids.Contains(s.Id)).ToList());
        upgrades = null; // the next look asks winget again
    }

    async void OnPinSoftware(object sender, RoutedEventArgs e)
    {
        var selected = software.Where(s => s.Selected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L.T("Cochez au moins un logiciel."));
            return;
        }
        if (Ask(L.F("Ne plus proposer {0} logiciel(s) ?\n\nÉpinglé(s) dans winget : plus proposé(s) ici, ni par la vérification hebdomadaire, ni par « winget upgrade --all ». ", selected.Count) +
                L.T("« Réafficher les logiciels écartés » les fait revenir.")) != MessageBoxResult.Yes)
            return;

        await RunBusy(Lane.Software, L.T("Épinglage dans winget…"), async () =>
        {
            var pinned = new List<SoftwareUpdate>();
            var failed = new List<string>();
            foreach (var app in selected)
            {
                int code = await WinGet.PinAsync(app.Id);
                if (code == 0) pinned.Add(app);
                else failed.Add(WingetResults.Failure(app.Name, code));
            }
            Settings.SoftwarePinned = Settings.SoftwarePinned.Union(pinned.Select(p => p.Id), StringComparer.OrdinalIgnoreCase).ToHashSet();
            foreach (var app in pinned) Journal.Add(Journal.Software, L.F("{0} : {1}", app.Name, L.T("n'est plus proposé (épinglé dans winget)")));
            ForgetSoftware(pinned);
            return failed.Count == 0
                ? L.F("{0} logiciel(s) écarté(s).", pinned.Count)
                : L.F("{0} logiciel(s) écarté(s). Échec : {1}.", pinned.Count, string.Join(", ", failed));
        });
    }

    async void OnUnpinSoftware(object sender, RoutedEventArgs e)
    {
        var ids = Settings.SoftwarePinned.ToList();
        await RunBusy(Lane.Software, L.T("Retrait des épinglages…"), async () =>
        {
            var failed = new List<string>();
            var stillPinned = new HashSet<string>();
            foreach (var id in ids)
                if (await WinGet.UnpinAsync(id) is var code && !WingetResults.Unpinned(code))
                {
                    failed.Add(WingetResults.Failure(id, code));
                    stillPinned.Add(id); // kept: forgotten, it could never be taken back from here (winget missing, a timeout…)
                }
            Settings.SoftwarePinned = stillPinned;
            Journal.Add(Journal.Software, L.F("{0} logiciel(s) de nouveau proposé(s) par winget.", ids.Count - failed.Count));
            ShowPinned();
            upgrades = null; // the next look asks winget again
            return L.F("{0} logiciel(s) de nouveau proposé(s) : « Rechercher » le(s) montre.", ids.Count - failed.Count)
                   + (failed.Count > 0 ? L.F(" Échec : {0}.", string.Join(", ", failed)) + L.T(" Ils restent dans la liste : réessayez, ou retirez l'épinglage à la main avec « winget pin remove --id … ».") : "");
        });
    }

    /// <summary>How many programs this app stopped winget offering, and the way back.</summary>
    void ShowPinned()
    {
        int count = Settings.SoftwarePinned.Count;
        PinnedPanel.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PinnedText.Text = L.F("{0} logiciel(s) que winget ne propose plus.", count);
    }

    async void OnUpgradeSoftware(object sender, RoutedEventArgs e)
    {
        var selected = software.Where(s => s.Selected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L.T("Cochez au moins un logiciel."));
            return;
        }

        await RunBusy(Lane.Software, L.T("Mise à jour des logiciels…"), async stop =>
        {
            SoftwareBar.IsIndeterminate = false;
            SoftwareBar.Maximum = selected.Count;
            var done = new List<SoftwareUpdate>();
            var failed = new List<string>();
            bool restart = false;
            int i = 0;
            // "Arrêter" lets the current installer finish: one cut short can leave the program broken.
            for (; i < selected.Count && !stop.IsCancellationRequested; i++)
            {
                var app = selected[i];
                SetStatus(L.F("Logiciel {0} sur {1} : {2}…", i + 1, selected.Count, app.Name), Lane.Software);
                int code = await WinGet.UpgradeAsync(app.Id);
                var outcome = WingetResults.Of(code).Outcome;
                switch (outcome)
                {
                    case WingetOutcome.Done or WingetOutcome.DoneRestart:
                        done.Add(app);
                        restart |= outcome == WingetOutcome.DoneRestart;
                        Journal.Add(Journal.Software, L.F("{0} : {1} → {2}", app.Name, app.Version, app.Available));
                        break;
                    case WingetOutcome.AlreadyThere:
                        done.Add(app); // nothing to do after all: it leaves the list, with nothing to note
                        break;
                    default:
                        failed.Add(WingetResults.Failure(app.Name, code));
                        break;
                }
                SoftwareBar.Value = i + 1;
            }
            ForgetSoftware(done);
            return (failed.Count == 0
                    ? L.F("{0} logiciel(s) mis à jour.", done.Count)
                    : L.F("{0} sur {1} mis à jour. Échec : {2}.", done.Count, selected.Count, string.Join(", ", failed)))
                   + (restart ? L.T(" Redémarrez le PC pour terminer.") + OnceTheOtherEnds(Lane.Software) : "")
                   + (i < selected.Count ? L.F(" Arrêté : {0} restant(s).", selected.Count - i) : "");
        });
    }

    async Task LoadPrograms()
    {
        try
        {
            programs = await Task.Run(InstalledPrograms.List);
            ApplyProgramFilter();
        }
        catch (Exception e)
        {
            SetStatus(L.T("Lecture des programmes installés impossible : ") + Errors.Describe(e));
        }
    }

    void OnProgramFilterChanged(object sender, TextChangedEventArgs e) => ApplyProgramFilter();

    void ApplyProgramFilter()
    {
        var filter = ProgramFilter.Text.Trim();
        ProgramGrid.ItemsSource = filter.Length == 0
            ? programs
            : programs.Where(p => p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                                  || p.Publisher.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }

    async void OnUninstall(object sender, RoutedEventArgs e)
    {
        if (ProgramGrid.SelectedItem is not InstalledProgram program)
        {
            SetStatus(L.T("Sélectionnez un programme dans la liste."));
            return;
        }
        if (Ask(L.F("Désinstaller « {0} » ?\n\nSon propre désinstalleur va s'ouvrir.", program.Name)) != MessageBoxResult.Yes) return;

        await RunBusy(Lane.Software, L.F("Désinstallation de {0} : suivez son désinstalleur…", program.Name), async () =>
        {
            try
            {
                using var process = InstalledPrograms.Uninstall(program);
                if (process is not null) await process.WaitForExitAsync();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return L.T("Désinstallation annulée.");
            }
            uninstalled = program;
            await LoadPrograms();
            if (InstalledPrograms.StillInstalled(program))
                return L.F("{0} est toujours installé (désinstallation annulée ou pas terminée). ", program.Name) +
                       L.T("Une fois terminée, cliquez sur « Chercher les restes ».");
            await ShowLeftovers(program);
            return Logged(Journal.Software, L.F("{0} est désinstallé.", program.Name));
        });
    }

    async void OnFindLeftovers(object sender, RoutedEventArgs e)
    {
        if (uninstalled is null)
        {
            SetStatus(L.T("Désinstallez d'abord un programme ici : ses restes seront alors cherchés."));
            return;
        }
        if (InstalledPrograms.StillInstalled(uninstalled))
        {
            SetStatus(L.F("{0} est encore installé : ses dossiers servent toujours.", uninstalled.Name));
            return;
        }
        await ShowLeftovers(uninstalled);
    }

    async Task ShowLeftovers(InstalledProgram program)
    {
        leftovers = await Task.Run(() => Leftovers.Find(program.Name, program.Publisher, program.InstallLocation, LeftoverRoots.Current,
            InstalledPrograms.List().Select(p => p.InstallLocation)));
        LeftoverList.ItemsSource = leftovers;
        LeftoverHeading.Text = leftovers.Count == 0
            ? L.F("« {0} » n'a laissé aucun dossier reconnaissable.", program.Name)
            : L.F("Dossiers laissés par « {0} » :", program.Name);
        RecycleButton.Visibility = leftovers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LeftoverCard.Visibility = Visibility.Visible;
    }

    async void OnRecycleLeftovers(object sender, RoutedEventArgs e)
    {
        var selected = leftovers.Where(l => l.Selected).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L.T("Cochez au moins un dossier."));
            return;
        }
        if (Ask(L.F("Mettre {0} dossier(s) à la corbeille ?\n\n", selected.Count) + string.Join("\n", selected.Select(l => l.Path)))
            != MessageBoxResult.Yes)
            return;

        await RunBusy(Lane.Software, L.T("Mise à la corbeille…"), async () =>
        {
            // The user's own folders need no rights; done here, on the window's thread,
            // because the Recycle Bin's dialogs need it.
            var owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int recycled = 0;
            foreach (var leftover in selected.Where(l => !l.NeedsAdmin))
                if (Leftovers.IsSafeToRecycle(leftover.Path, LeftoverRoots.Current, out _) && NativeFiles.Recycle(leftover.Path, owner))
                    recycled++;
            var machine = selected.Where(l => l.NeedsAdmin).Select(l => l.Path).ToArray();
            if (machine.Length > 0)
            {
                SetStatus(L.T("En attente de l'autorisation administrateur…"), Lane.Software);
                recycled += await RunAdminAsync<int>(AdminCommand.Recycle, machine);
            }
            leftovers = leftovers.Where(l => System.IO.Directory.Exists(l.Path)).ToList();
            LeftoverList.ItemsSource = leftovers;
            RecycleButton.Visibility = leftovers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (recycled > 0) Journal.Add(Journal.Cleanup, L.F("{0} dossier(s) mis à la corbeille : récupérable(s) depuis celle-ci.", recycled));
            return recycled == selected.Count
                ? L.F("{0} dossier(s) mis à la corbeille : récupérable(s) depuis celle-ci.", recycled)
                : L.F("{0} dossier(s) sur {1} mis à la corbeille ; les autres sont restés en place.", recycled, selected.Count);
        });
    }
}
