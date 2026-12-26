using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DriverUpdater.Maintenance;

public sealed class StartupEntry
{
    /// <summary>The Run value name, or the shortcut's file name in a Startup folder.</summary>
    public required string Name { get; init; }
    public required string Kind { get; init; } // StartupApps.Run, Run32, Folder, Store or Task
    public required bool Machine { get; init; } // for every user: changing it needs administrator rights
    public required string Command { get; init; }
    public required string Program { get; init; }
    public required string Publisher { get; init; }
    public bool Enabled { get; set; }
    public string Impact { get; set; } = "—";
    /// <summary>A Store app's name, as Windows shows it.</summary>
    public string? DisplayName { get; init; }

    public string Title => DisplayName ?? (Kind == StartupApps.Folder ? Path.GetFileNameWithoutExtension(Name) : Name);
    /// <summary>Switched here; a Store app's startup task only in Windows' Settings.</summary>
    public bool CanSwitch => Kind != StartupApps.Store;
    public string Scope => Machine ? L.T("Tous les utilisateurs") : L.T("Vous");
}

/// <summary>
/// Programs Windows starts at sign-in, from the same places Task Manager reads, switched
/// on and off the same way (see <see cref="StartupApproval"/>). Nothing is ever deleted.
/// Store apps' startup tasks are listed too, only to be seen: Windows' Settings switch them.
/// So are the scheduled tasks that start a program at sign-in (<see cref="StartupTasks"/>).
/// </summary>
public static class StartupApps
{
    public const string Run = "run", Run32 = "run32", Folder = "folder", Store = "store", Task = "task";
    const string AppModel = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        AddRunValues(list, Run, machine: false);
        AddRunValues(list, Run, machine: true);
        AddRunValues(list, Run32, machine: true);
        AddShortcuts(list, machine: false);
        AddShortcuts(list, machine: true);
        AddStoreTasks(list);
        AddLogonTasks(list);
        return list.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Switches an entry on or off. It must exist: nothing is created for a name that isn't there.</summary>
    public static void SetEnabled(string kind, string name, bool machine, bool enabled)
    {
        if (kind == Task)
        {
            StartupTasks.SetEnabled(name, enabled);
            return;
        }
        if (!Exists(kind, name, machine)) throw new InvalidOperationException(L.F("Programme de démarrage introuvable : {0}", name));
        using var key = Hive(machine).CreateSubKey(ApprovedKey + ApprovedSubkey(kind));
        key.SetValue(name, StartupApproval.Value(enabled, DateTime.UtcNow), RegistryValueKind.Binary);
    }

    static void AddRunValues(List<StartupEntry> list, string kind, bool machine)
    {
        using var key = Hive(machine).OpenSubKey(kind == Run32 ? Run32Key : RunKey);
        if (key is null) return;
        foreach (var name in key.GetValueNames().Where(n => n.Length > 0))
        {
            if (key.GetValue(name) is not string command || command.Length == 0) continue;
            var program = CommandLine.Split(command).Program;
            list.Add(new StartupEntry
            {
                Name = name, Kind = kind, Machine = machine, Command = command, Program = program,
                Publisher = PublisherOf(program), Enabled = IsEnabled(kind, name, machine),
            });
        }
    }

    static void AddShortcuts(List<StartupEntry> list, bool machine)
    {
        var folder = StartupFolder(machine);
        if (!Directory.Exists(folder)) return;
        dynamic? shell = null; // created once, only if there are shortcuts to read
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var program = file;
                if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    program = ShortcutTarget(shell ??= Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!, file);
                list.Add(new StartupEntry
                {
                    Name = name, Kind = Folder, Machine = machine, Command = program, Program = program,
                    Publisher = PublisherOf(program), Enabled = IsEnabled(Folder, name, machine),
                });
            }
        }
        finally
        {
            if (shell is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>
    /// The startup tasks Store apps declare (the new Teams, WhatsApp…), each with its state as
    /// Windows keeps it: 2 on, 4 on by a policy; 0, 1 and 3 off.
    /// </summary>
    static void AddStoreTasks(List<StartupEntry> list)
    {
        using var apps = Registry.CurrentUser.OpenSubKey(AppModel + "SystemAppData");
        if (apps is null) return;
        using var packages = Registry.CurrentUser.OpenSubKey(AppModel + @"Repository\Packages");
        var installed = packages?.GetSubKeyNames() ?? [];
        foreach (var family in apps.GetSubKeyNames())
        {
            using var app = apps.OpenSubKey(family);
            foreach (var task in app?.GetSubKeyNames() ?? [])
            {
                using var key = app!.OpenSubKey(task);
                if (key?.GetValue("State") is not int state) continue; // the app's other data, not a startup task
                list.Add(new StartupEntry
                {
                    Name = family + @"\" + task, Kind = Store, Machine = false, Command = family, Program = "", Publisher = "",
                    Enabled = state is 2 or 4, DisplayName = PackageName(family, installed, packages!),
                });
            }
        }
    }

    /// <summary>
    /// The scheduled tasks that start a program at sign-in. Unreadable (no Task Scheduler, a policy):
    /// the rest of the list stands without them.
    /// </summary>
    static void AddLogonTasks(List<StartupEntry> list)
    {
        List<LogonTask> tasks;
        try
        {
            tasks = StartupTasks.List();
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            return;
        }
        foreach (var task in tasks)
            list.Add(new StartupEntry
            {
                Name = task.Path, Kind = Task, Machine = task.AllUsers, Command = $"{task.Program} {task.Arguments}".Trim(),
                Program = task.Program, Publisher = PublisherOf(task.Program), Enabled = task.Enabled,
                DisplayName = L.F("{0} (tâche planifiée)", task.Name),
            });
    }

    // "MSTeams_8wekyb3d8bbwe" is "Microsoft Teams" in the package's own name, often a resource
    // ("@{…?ms-resource://…}") Windows reads for us; without it, the family's first part.
    static string PackageName(string family, string[] installed, RegistryKey? packages)
    {
        var (name, publisher) = family.LastIndexOf('_') is > 0 and var cut ? (family[..cut], family[(cut + 1)..]) : (family, "");
        var full = installed.FirstOrDefault(p => p.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase)
                                                 && p.EndsWith("_" + publisher, StringComparison.OrdinalIgnoreCase));
        using var package = full is null ? null : packages?.OpenSubKey(full);
        if (package?.GetValue("DisplayName") is string { Length: > 0 } shown)
        {
            // As the app's manifest writes it ("ms-resource:AppName"): Windows wants it whole, with its package.
            const string Resource = "ms-resource:";
            if (shown.StartsWith(Resource, StringComparison.OrdinalIgnoreCase))
            {
                var key = shown[Resource.Length..];
                if (!key.StartsWith("//", StringComparison.Ordinal))
                    shown = $"{Resource}//{name}/{(key.Contains('/') ? key.TrimStart('/') : "Resources/" + key)}";
                shown = $"@{{{full}?{shown}}}";
            }
            if (!shown.StartsWith('@')) return shown;
            var buffer = new char[512];
            if (SHLoadIndirectString(shown, buffer, buffer.Length, IntPtr.Zero) == 0 && buffer[0] != '\0')
                return new string(buffer, 0, Array.IndexOf(buffer, '\0'));
        }
        return name[(name.LastIndexOf('.') + 1)..];
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int SHLoadIndirectString(string source, char[] output, int size, IntPtr reserved);

    static bool IsEnabled(string kind, string name, bool machine)
    {
        using var key = Hive(machine).OpenSubKey(ApprovedKey + ApprovedSubkey(kind));
        return StartupApproval.IsEnabled(key?.GetValue(name) as byte[]);
    }

    static bool Exists(string kind, string name, bool machine)
    {
        if (kind == Folder)
            return name.IndexOfAny(['\\', '/']) < 0 && File.Exists(Path.Combine(StartupFolder(machine), name));
        if (kind == Run32 && !machine) return false;
        using var key = Hive(machine).OpenSubKey(kind == Run32 ? Run32Key : RunKey);
        return key?.GetValueNames().Contains(name) == true;
    }

    static string ApprovedSubkey(string kind) => kind switch
    {
        Run => "Run",
        Run32 => "Run32",
        Folder => "StartupFolder",
        _ => throw new ArgumentException(L.F("Type d'entrée inconnu : {0}", kind)),
    };

    static RegistryKey Hive(bool machine) => machine ? Registry.LocalMachine : Registry.CurrentUser;

    static string StartupFolder(bool machine) =>
        Environment.GetFolderPath(machine ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);

    static string ShortcutTarget(dynamic shell, string shortcut)
    {
        try
        {
            return (string)shell.CreateShortcut(shortcut).TargetPath is { Length: > 0 } target ? target : shortcut;
        }
        catch (Exception)
        {
            return shortcut; // unreadable shortcut: show the shortcut itself
        }
    }

    internal static string PublisherOf(string program)
    {
        try
        {
            return File.Exists(program) ? FileVersionInfo.GetVersionInfo(program).CompanyName?.Trim() ?? "" : "";
        }
        catch (Exception)
        {
            return "";
        }
    }
}
