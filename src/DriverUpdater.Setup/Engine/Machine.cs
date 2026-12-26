using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DriverUpdater.Setup;

/// <summary>What the installer does to Windows itself: processes, shortcuts, the entry in Windows' app list.</summary>
public static class Machine
{
    public const string AppName = "Driver Updater";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DriverUpdater";
    // The previous installer (Inno Setup) wrote its entry here. It is read, then replaced by ours.
    const string LegacyKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{16772057-8B78-4AC1-BD9C-C0B08C365D74}_is1";
    const string WeeklyTask = "Driver Updater weekly check"; // same name as WeeklyCheck.TaskName in the app

    /// <summary>Always Program Files, never a path read from the registry or the command line: the folder is deleted on uninstall.</summary>
    public static string AppDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
    public static string AppExe => Path.Combine(AppDir, "DriverUpdater.exe");
    public static string SetupCopy => Path.Combine(AppDir, PayloadFiles.SetupFolder, "DriverUpdater-Setup.exe");
    public static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk");
    public static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), AppName + ".lnk");

    /// <summary>This installer's own file.</summary>
    public static string Self => Assembly.GetExecutingAssembly().Location;

    /// <summary>The version this installer carries, "1.2.3".</summary>
    public static string ThisVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
    }

    /// <summary>The installed version, or null. Windows' 64-bit view: the installer is a 64-bit program, and so is the app.</summary>
    public static string? InstalledVersion()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        foreach (var name in new[] { UninstallKey, LegacyKey })
        {
            using var key = machine.OpenSubKey(name);
            if (key?.GetValue("DisplayVersion") is string version && version.Length > 0) return version;
        }
        return null;
    }

    /// <summary>-1: this installer is older than what is installed, 0: same version, 1: newer. An unreadable version counts as newer.</summary>
    public static int CompareWithInstalled(string? installed) =>
        Version.TryParse(installed, out var old) && Version.TryParse(ThisVersion, out var current) ? current.CompareTo(old) : 1;

    /// <summary>The shortcuts as they are now (an update keeps them as they were); a first install gets the Start menu one.</summary>
    public static (bool StartMenu, bool Desktop) CurrentShortcuts() =>
        InstalledVersion() is null ? (true, false) : (File.Exists(StartMenuLink), File.Exists(DesktopLink));

    /// <summary>Asks the app to close, then ends it. Only the copy in Program Files: a portable one elsewhere holds none of our files.</summary>
    public static void CloseApp()
    {
        foreach (var process in Process.GetProcessesByName("DriverUpdater"))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is not { } path || !path.StartsWith(AppDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    if (process.CloseMainWindow()) process.WaitForExit(8000);
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
    }

    /// <summary>Makes the shortcut, or removes it.</summary>
    public static void SetShortcut(string link, bool wanted)
    {
        if (!wanted)
        {
            if (File.Exists(link)) File.Delete(link);
            return;
        }
        var shell = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell est introuvable : impossible de créer le raccourci.");
        dynamic wsh = Activator.CreateInstance(shell)!;
        dynamic shortcut = wsh.CreateShortcut(link);
        try
        {
            shortcut.TargetPath = AppExe;
            shortcut.WorkingDirectory = AppDir;
            shortcut.IconLocation = AppExe + ",0";
            shortcut.Description = AppName;
            shortcut.Save();
        }
        finally
        {
            Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(wsh);
        }
    }

    /// <summary>The entry in Windows' app list: its name, "Modifier" and "Désinstaller" (this installer, kept in the app's folder).</summary>
    public static void Register(string version)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", "Augaton");
        key.SetValue("URLInfoAbout", "https://github.com/Augaton/driver_updater");
        key.SetValue("DisplayIcon", AppExe);
        key.SetValue("InstallLocation", AppDir);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("UninstallString", $"\"{SetupCopy}\" /uninstall");
        key.SetValue("QuietUninstallString", $"\"{SetupCopy}\" /uninstall /VERYSILENT /SUPPRESSMSGBOXES");
        key.SetValue("ModifyPath", $"\"{SetupCopy}\" /modify");
        key.SetValue("NoModify", 0, RegistryValueKind.DWord);
        machine.DeleteSubKeyTree(LegacyKey, throwOnMissingSubKey: false);
    }

    public static void Unregister()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        machine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        machine.DeleteSubKeyTree(LegacyKey, throwOnMissingSubKey: false);
    }

    /// <summary>
    /// What the app keeps for this user outside its folder: the weekly check's task and what it remembers.
    /// Fails harmlessly when the check was never turned on.
    /// </summary>
    public static void ForgetWeeklyCheck()
    {
        using (var task = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            Arguments = $"/Delete /TN \"{WeeklyTask}\" /F",
            CreateNoWindow = true,
            UseShellExecute = false,
        }))
            task?.WaitForExit(15000);
        using var user = Registry.CurrentUser;
        user.DeleteSubKeyTree(@"Software\Driver Updater", throwOnMissingSubKey: false);
    }

    /// <summary>
    /// The running installer sits in the folder being removed and cannot delete itself: a command waits for it to
    /// end, then removes it and the folders left empty. It runs from System32: started in the folder it removes, it
    /// would hold it open, and started in a folder anyone can write to, it could find another "ping" there.
    /// </summary>
    public static void RemoveSelfLater(string exe)
    {
        var setupDir = Path.GetDirectoryName(exe)!;
        var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            WorkingDirectory = Environment.SystemDirectory,
            Arguments = $"/d /c {ping} 127.0.0.1 -n 4 >nul & del /f /q \"{exe}\" & rmdir \"{setupDir}\" & rmdir \"{AppDir}\"",
            CreateNoWindow = true,
            UseShellExecute = false,
        })?.Dispose();
    }

    /// <summary>Starts the app as the user who opened the installer, not with the installer's administrator rights: Explorer does the launch.</summary>
    public static void LaunchApp() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
        {
            Arguments = $"\"{AppExe}\"",
            UseShellExecute = false,
        })?.Dispose();
}
