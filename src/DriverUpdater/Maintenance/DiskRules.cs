namespace DriverUpdater.Maintenance;

/// <summary>What Windows reports of a disk's health (MSFT_PhysicalDisk.HealthStatus).</summary>
public enum DiskHealth { Good, Warning, Failing, Unknown }

/// <summary>When a disk that calls itself healthy still deserves a warning.</summary>
public static class DiskRules
{
    /// <summary>Share of the rated endurance used from which an SSD is flagged: it still works, and a backup is due.</summary>
    public const int WearWarning = 80;

    public static DiskHealth Judge(DiskHealth reported, int? wear) =>
        reported == DiskHealth.Good && wear >= WearWarning ? DiskHealth.Warning : reported;
}
