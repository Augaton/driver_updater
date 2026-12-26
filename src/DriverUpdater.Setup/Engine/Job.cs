using System.IO.Compression;

namespace DriverUpdater.Setup;

/// <summary>
/// Installing, repairing, updating and uninstalling, in the order the window lists them. <c>report</c> gets the
/// progress in percent; a step is done at the percent named in <see cref="Done"/>.
/// </summary>
public static class Job
{
    /// <summary>The percent at which each of the five steps is finished (the window ticks its list with these).</summary>
    public static readonly int[] Done = [5, 80, 88, 95, 100];

    const string PayloadName = "DriverUpdater.Setup.Payload";

    public static bool HasPayload => typeof(Job).Assembly.GetManifestResourceNames().Contains(PayloadName);

    public static void Install(bool startMenu, bool desktop, Action<int> report, Action<string> log)
    {
        report(0);
        // Unpacked in memory first: if that fails, nothing on the PC has changed.
        using var zip = OpenPayload();

        log("Fermeture de l'appli");
        Machine.CloseApp();
        report(Done[0]);

        log("Copie des fichiers");
        Directory.CreateDirectory(Machine.AppDir);
        var written = PayloadFiles.Extract(zip, Machine.AppDir, share => report(Done[0] + (int)(share * (Done[1] - Done[0] - 1))));
        PayloadFiles.RemoveOthers(Machine.AppDir, written);
        report(Done[1]);

        log("Raccourcis");
        Machine.SetShortcut(Machine.StartMenuLink, startMenu);
        Machine.SetShortcut(Machine.DesktopLink, desktop);
        report(Done[2]);

        log("Entrée dans Applications installées");
        KeepSetupCopy();
        Machine.Register(Machine.ThisVersion);
        report(Done[3]);

        log("Terminé");
        report(Done[4]);
    }

    // A zip that only holds the files together, compressed as a whole (build/pack.ps1).
    static ZipArchive OpenPayload()
    {
        using var payload = typeof(Job).Assembly.GetManifestResourceStream(PayloadName)
            ?? throw new InvalidOperationException(Texts.T("Cet installateur ne contient pas l'application."));
        var packed = new MemoryStream((int)payload.Length);
        payload.CopyTo(packed);
        return new ZipArchive(new MemoryStream(Lzms.Decompress(packed.GetBuffer())), ZipArchiveMode.Read);
    }

    public static void Uninstall(Action<int> report, Action<string> log)
    {
        report(0);
        log("Fermeture de l'appli");
        Machine.CloseApp();
        Machine.ForgetWeeklyCheck();
        report(Done[0]);

        log("Suppression des fichiers");
        var self = Machine.Self;
        var insideApp = self.StartsWith(Path.GetDirectoryName(Machine.SetupCopy)! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        var failed = PayloadFiles.RemoveAll(Machine.AppDir, insideApp ? self : null);
        if (failed.Count > 0)
            throw new IOException(Texts.F("Impossible de supprimer : {0}", string.Join(", ", failed.Take(3).Select(Path.GetFileName))));
        report(Done[1]);

        log("Raccourcis");
        Machine.SetShortcut(Machine.StartMenuLink, false);
        Machine.SetShortcut(Machine.DesktopLink, false);
        report(Done[2]);

        log("Retrait de Applications installées");
        Machine.Unregister();
        report(Done[3]);

        if (insideApp) Machine.RemoveSelfLater(self);
        log("Terminé");
        report(Done[4]);
    }

    /// <summary>The installer's own copy, for "Modifier" and "Désinstaller" in Windows' list. Not over itself when it runs from there.</summary>
    static void KeepSetupCopy()
    {
        var self = Machine.Self;
        if (string.Equals(self, Machine.SetupCopy, StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Machine.SetupCopy)!);
        File.Copy(self, Machine.SetupCopy, overwrite: true);
    }
}
