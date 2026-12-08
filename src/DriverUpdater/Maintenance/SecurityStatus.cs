using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DriverUpdater.Maintenance;

/// <summary>
/// The basics Windows Security already watches, read from Windows itself: antivirus on and up
/// to date (Security Center), firewall on, Windows updates waiting. No "security score":
/// only facts, each with where to fix it.
/// </summary>
public static class SecurityStatus
{
    public static SecurityState Read(bool askWindowsUpdate)
    {
        var firewall = Firewall();
        // A suite's firewall only matters when Windows' own is not on.
        return new SecurityState(Antiviruses(), firewall, askWindowsUpdate ? PendingWindowsUpdates() : null,
            firewall == true ? [] : OtherFirewalls(), RestartPending(), SecureBoot());
    }

    /// <summary>Whether the 2023 Secure Boot certificates are in place; null if Secure Boot is off or unreadable.</summary>
    static SecureBootCertificates? SecureBoot()
    {
        try
        {
            using var boot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot");
            using var servicing = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing");
            // Microsoft's page names the Control\SecureBoot key for the status and …\Servicing for the error; the
            // status is read from both, Servicing first, so a PC that keeps it on either side is read right.
            return SecureBootRules.Certificates(Tuning.Machine.SecureBootOn(),
                servicing?.GetValue("UEFICA2023Status") ?? boot?.GetValue("UEFICA2023Status"),
                servicing?.GetValue("UEFICA2023Error") is not null);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return null; // unreadable: said nothing rather than guessed
        }
    }

    /// <summary>
    /// Windows waits for a restart to finish installing updates: its servicing stack says so, or
    /// Windows Update does. Each key exists only while that is so, and any user may read it.
    /// PendingFileRenameOperations is left out: programs leave entries there no restart is waited for.
    /// </summary>
    static bool RestartPending()
    {
        try
        {
            using var servicing = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            using var update = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            return servicing is not null || update is not null;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>An active antivirus other than Microsoft Defender: Defender then stays passive on purpose.</summary>
    public static bool OtherAntivirus() => SecurityCenter.OtherActiveAntivirus(Antiviruses());

    static List<Antivirus> Antiviruses() =>
        Products("AntiVirusProduct", "Antivirus")
            .Select(a => new Antivirus(a.Name, SecurityCenter.IsEnabled(a.State), SecurityCenter.IsUpToDate(a.State)))
            .ToList();

    // A security suite registers its firewall with Security Center, as it does its antivirus.
    static List<string> OtherFirewalls() =>
        Products("FirewallProduct", L.T("Pare-feu")).Where(f => SecurityCenter.IsEnabled(f.State)).Select(f => f.Name).ToList();

    // Security Center does not exist on Windows Server: nothing listed then.
    static List<(string Name, uint State)> Products(string wmiClass, string unnamed)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", $"SELECT displayName, productState FROM {wmiClass}");
            using var results = searcher.Get();
            return results.Cast<ManagementBaseObject>()
                .Select(p => (p["displayName"] as string ?? unnamed, Convert.ToUInt32(p["productState"] ?? 0u)))
                .ToList();
        }
        catch (ManagementException)
        {
            return [];
        }
    }

    // Each of the domain, private and public profiles; "on" when the profile in use is on.
    static bool? Firewall()
    {
        object? policy = null;
        try
        {
            var firewall = policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            object? Get(string property, params object[] args) =>
                firewall.GetType().InvokeMember(property, BindingFlags.GetProperty, null, firewall, args, System.Globalization.CultureInfo.InvariantCulture);
            int current = Convert.ToInt32(Get("CurrentProfileTypes"), System.Globalization.CultureInfo.InvariantCulture);
            foreach (int profile in new[] { 1, 2, 4 })
                if ((current & profile) != 0 && Get("FirewallEnabled", profile) is false) return false;
            return true;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or TargetInvocationException or TypeLoadException or MissingMethodException)
        {
            return null;
        }
        finally
        {
            if (policy is not null && Marshal.IsComObject(policy)) Marshal.ReleaseComObject(policy);
        }
    }

    static int? PendingWindowsUpdates()
    {
        try
        {
            return WindowsUpdateDrivers.CountPendingSoftware();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException)
        {
            return null;
        }
    }
}
