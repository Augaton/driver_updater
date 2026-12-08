using System.IO;

namespace DriverUpdater.Admin;

public sealed record InstallResult(string UpdateId, string Title, bool Succeeded, string Detail, bool RebootRequired);
public sealed record InstallReport(string RestorePoint, bool Cancelled, List<InstallResult> Results);
/// <param name="Failed">The drivers pnputil refused to export, with its code.</param>
public sealed record BackupReport(string Folder, int Count, List<string> Failed);
public sealed record ImportReport(string RestorePoint, bool Cancelled, bool RebootRequired);
public sealed record HealthReport(List<Disk> Disks, List<Battery> Batteries);

/// <summary>
/// The administrator side of <see cref="Elevation"/>: started with one command, it does
/// that, reports through the pipe and exits.
/// </summary>
public static class AdminHelper
{
    public static async Task RunAsync(App app, string[] args)
    {
        int exitCode = 0;
        HelperChannel? channel = null;
        try
        {
            // --admin <pipe> <command> [arguments…]
            if (args.Length < 3) throw new ArgumentException(L.T("Arguments manquants."));
            channel = await HelperChannel.ConnectAsync(args[1]);
            if (!await channel.WaitForGoAsync())
                throw new UnauthorizedAccessException(L.T("Refusé : seule la fenêtre de Driver Updater peut commander ce module."));
            var command = AdminCommand.Parse(args[2..]);
            // "version" changes nothing, which lets the tests check the whole path.
            if (command.Name != AdminCommand.Version && !channel.FromThisApp)
                throw new UnauthorizedAccessException(L.T("Refusé : seule la fenêtre de Driver Updater peut commander ce module."));
            channel.Result(await ExecuteAsync(command, channel));
        }
        catch (Exception e)
        {
            exitCode = 1;
            try
            {
                channel?.Error(Errors.Describe(e));
            }
            catch (IOException)
            {
                // The window is gone: nobody left to tell.
            }
        }
        finally
        {
            channel?.Dispose();
            app.Shutdown(exitCode);
        }
    }

    static async Task<object?> ExecuteAsync(AdminCommand command, HelperChannel channel)
    {
        switch (command.Name)
        {
            case AdminCommand.Version:
                return typeof(AdminHelper).Assembly.GetName().Version!.ToString();

            case AdminCommand.Install:
                return await InstallAsync(command.Args, channel);

            case AdminCommand.Hide:
                channel.Progress(L.T("Recherche des pilotes à masquer…"));
                var toHide = await Task.Run(() => WindowsUpdateDrivers.FindByIds(command.Args));
                await Task.Run(() => toHide.ForEach(WindowsUpdateDrivers.Hide));
                // Only those Windows Update still offers: one installed or withdrawn meanwhile is not
                // hidden, and the window must not write that it is.
                return toHide.Select(d => d.UpdateId).ToList();

            case AdminCommand.Unhide:
                return await Task.Run(WindowsUpdateDrivers.UnhideAll);

            case AdminCommand.ExportDrivers:
                var (folder, count, failed) = await DriverBackup.ExportAsync(command.Args[0], channel.Progress);
                return new BackupReport(folder, count, failed);

            case AdminCommand.ImportDrivers:
                var point = await RestorePointAsync(channel);
                if (point is null) return new ImportReport("", true, false);
                channel.Progress(L.T("Installation des pilotes sauvegardés…"));
                return new ImportReport(point, false, await DriverBackup.ImportAsync(command.Args[0]));

            case AdminCommand.CleanWindowsTemp:
                var cutoff = DateTime.UtcNow - TempCleaner.MinAge;
                var windowsTemp = new TempCleaner.Target(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), Recursive: true);
                var scan = await Task.Run(() => TempCleaner.Find([windowsTemp], cutoff));
                return await Task.Run(() => TempCleaner.Delete(scan.Files, cutoff));

            case AdminCommand.Health:
                return new HealthReport(await Task.Run(SystemInfo.Disks), await Task.Run(SystemInfo.Batteries));

            case AdminCommand.Sfc:
                return await Repair.SystemFilesAsync(channel.Progress);
            case AdminCommand.RepairWindows:
                return await Repair.WindowsAsync(channel.Progress);
            case AdminCommand.DismCleanup:
                return await Repair.ComponentCleanupAsync(channel.Progress);

            case AdminCommand.StartupSet:
                StartupApps.SetEnabled(command.Args[0], command.Args[1], machine: true, enabled: command.Args[2] == "on");
                return true;

            case AdminCommand.Recycle:
                return Recycle(command.Args);

            case AdminCommand.BootReport:
                return await Task.Run(BootLog.Read);

            case AdminCommand.InstallCatalog:
                return await InstallCatalogAsync(command.Args, channel);

            case AdminCommand.InstallAll:
                return await InstallAllAsync(command.Args, channel);

            case AdminCommand.Rollback:
                channel.Progress(L.T("Retour au pilote précédent…"));
                return await Task.Run(() => DriverRollback.RollBack(command.Args[0]));

            case AdminCommand.TweakApply or AdminCommand.TweakUndo:
                // Each on its own: the window journals exactly what changed.
                var tweaks = command.Args.Select(id => DriverUpdater.Tuning.TweakCatalog.Find(id)!).ToList();
                return await Task.Run(() => DriverUpdater.Tuning.Tuner.ApplyEach(tweaks, command.Name == AdminCommand.TweakApply,
                    tweak => channel.Progress(tweak.Title + "…")));

            case AdminCommand.InstallNvidia:
            {
                if (await RestorePointAsync(channel) is not { } restorePoint) return new NvidiaInstallReport("", true, "", 0);
                var (version, exitCode) = await NvidiaDrivers.InstallAsync(command.Args[0], command.Args[1] == AdminCommand.NvidiaStudio, channel.Progress);
                return new NvidiaInstallReport(restorePoint, false, version, exitCode);
            }

            case AdminCommand.RestorePoints:
                return await Task.Run(SystemInfo.RestorePoints);

            case AdminCommand.CleanLeftovers:
                return await WindowsLeftovers.CleanAsync(channel.Progress);

            case AdminCommand.RestoreEnable:
                return await Task.Run(SystemInfo.EnableRestoreProtection);

            case AdminCommand.CreateRestorePoint:
                channel.Progress(L.T("Création du point de restauration, cela peut prendre une minute…"));
                return await Task.Run(() => SystemInfo.CreateRestorePoint(onDemand: true));

            case AdminCommand.DriverStore:
                return await DriverStore.RemovableAsync(channel.Progress);

            case AdminCommand.DeleteDrivers:
                return await DriverStore.DeleteAsync(command.Args, channel.Progress);

            default:
                throw new ArgumentException(L.F("Commande non prise en charge : {0}", command.Name));
        }
    }

    static async Task<InstallReport> InstallAsync(IReadOnlyList<string> ids, HelperChannel channel)
    {
        var point = await RestorePointAsync(channel);
        if (point is null) return new InstallReport("", true, []);

        channel.Progress(L.T("Recherche des pilotes sur Windows Update…"));
        var drivers = await Task.Run(() => WindowsUpdateDrivers.FindByIds(ids));
        var results = new List<InstallResult>();
        foreach (var driver in drivers)
        {
            channel.Progress(L.F("Pilote {0} sur {1} : {2}…", results.Count + 1, drivers.Count, driver.Title));
            var outcome = await Task.Run(() => WindowsUpdateDrivers.Install(driver));
            results.Add(new(driver.UpdateId, driver.Title, outcome.Succeeded, outcome.Detail, outcome.RebootRequired));
        }
        // Installed in the meantime, or withdrawn by Microsoft.
        foreach (var missing in ids.Except(drivers.Select(d => d.UpdateId), StringComparer.OrdinalIgnoreCase))
            results.Add(new(missing, missing, false, L.T("n'est plus proposé par Windows Update"), false));
        return new InstallReport(point, false, results);
    }

    /// <summary>
    /// Moves leftover folders of the all-users locations to the Recycle Bin (the user's own
    /// folders need no rights: the window recycles those). Each is checked again against the
    /// leftover rules with every folder on its way held open, so none can be swapped for a link
    /// between the check and the move. Returns how many went.
    /// </summary>
    static int Recycle(IReadOnlyList<string> folders)
    {
        var roots = LeftoverRoots.Current;
        foreach (var folder in folders)
            if (!Leftovers.IsSafeToRecycle(folder, roots, out bool machine) || !machine)
                throw new ArgumentException(L.F("Dossier refusé : {0}", folder));
        int recycled = 0;
        foreach (var folder in folders)
        {
            var root = Leftovers.MachineRootOf(folder, roots) ?? throw new ArgumentException(L.F("Dossier refusé : {0}", folder));
            using (NativeFiles.PinParents(root, folder))
            {
                if (NativeFiles.GenuineFolder(folder) is null || !Leftovers.IsSafeToRecycle(folder, roots, out _))
                    throw new ArgumentException(L.F("Dossier refusé : {0}", folder));
                if (NativeFiles.Recycle(folder, IntPtr.Zero)) recycled++;
            }
        }
        return recycled;
    }

    static async Task<CatalogInstallReport> InstallCatalogAsync(IReadOnlyList<string> ids, HelperChannel channel)
    {
        var point = await RestorePointAsync(channel);
        if (point is null) return new CatalogInstallReport("", true, []);
        var results = new List<CatalogInstallResult>();
        await InstallFromCatalogAsync(ids, channel, results);
        return new CatalogInstallReport(point, false, results);
    }

    /// <summary>The full report's "update everything": one restore point, then both sources.</summary>
    static async Task<CatalogInstallReport> InstallAllAsync(IReadOnlyList<string> items, HelperChannel channel)
    {
        var point = await RestorePointAsync(channel);
        if (point is null) return new CatalogInstallReport("", true, []);
        var results = new List<CatalogInstallResult>();

        var fromWindowsUpdate = items.Where(i => i.StartsWith(AdminCommand.FromWindowsUpdate, StringComparison.Ordinal))
            .Select(i => i[AdminCommand.FromWindowsUpdate.Length..]).ToList();
        if (fromWindowsUpdate.Count > 0)
        {
            channel.Progress(L.T("Recherche des pilotes sur Windows Update…"));
            var drivers = await Task.Run(() => WindowsUpdateDrivers.FindByIds(fromWindowsUpdate));
            foreach (var driver in drivers)
            {
                channel.Progress(L.F("Windows Update, pilote {0} sur {1} : {2}…", results.Count + 1, items.Count, driver.Title));
                var outcome = await Task.Run(() => WindowsUpdateDrivers.Install(driver));
                results.Add(new(driver.UpdateId, outcome.Succeeded, outcome.RebootRequired, outcome.Succeeded ? L.T("installé") : outcome.Detail));
            }
            foreach (var missing in fromWindowsUpdate.Except(drivers.Select(d => d.UpdateId), StringComparer.OrdinalIgnoreCase))
                results.Add(new(missing, false, false, L.T("n'est plus proposé par Windows Update")));
        }

        var fromCatalog = items.Where(i => i.StartsWith(AdminCommand.FromCatalog, StringComparison.Ordinal))
            .Select(i => i[AdminCommand.FromCatalog.Length..]).ToList();
        await InstallFromCatalogAsync(fromCatalog, channel, results);
        return new CatalogInstallReport(point, false, results);
    }

    static async Task InstallFromCatalogAsync(IReadOnlyList<string> ids, HelperChannel channel, List<CatalogInstallResult> results)
    {
        int done = 0;
        foreach (var id in ids)
        {
            channel.Progress(L.F("Pilote du fabricant {0} sur {1}…", ++done, ids.Count));
            try
            {
                results.Add(await DriverCatalog.InstallAsync(id, channel.Progress));
            }
            // Any failure is that driver's: the results of those already installed must reach the window.
            catch (Exception e) when (e is not OperationCanceledException || e is TaskCanceledException)
            {
                results.Add(new CatalogInstallResult(id, false, false, Errors.Describe(e)));
            }
        }
    }

    /// <summary>The restore point's message, or null if it failed and the user would rather stop.</summary>
    static async Task<string?> RestorePointAsync(HelperChannel channel)
    {
        channel.Progress(L.T("Création d'un point de restauration, cela peut prendre une minute…"));
        var point = await Task.Run(SystemInfo.CreateRestorePoint);
        if (point.Ok) return point.Message;
        // Off on many new PCs: offered here, where the safety net is needed, before "continue without".
        if (SystemInfo.ReadRestoreProtection() == RestoreProtection.Off
            && await channel.AskAsync(L.T("La protection du système est désactivée : Windows ne peut créer aucun point de restauration.\n\nL'activer maintenant ? Windows lui réserve quelques % du disque système.")))
        {
            var enabled = await Task.Run(SystemInfo.EnableRestoreProtection);
            point = enabled.Ok ? await Task.Run(SystemInfo.CreateRestorePoint) : enabled;
            if (point.Ok) return point.Message;
        }
        return await channel.AskAsync(point.Message + L.T("\n\nContinuer sans point de restauration ?")) ? point.Message : null;
    }
}
