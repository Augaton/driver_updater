using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace DriverUpdater.Tuning;

/// <summary>Facts about this PC that the gaming checks need, read without administrator rights.</summary>
public static class Machine
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid PowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    /// <summary>
    /// A laptop's or tablet's battery. Windows also counts a USB UPS as a system battery, but a
    /// short-term one: a desktop on a UPS stays a desktop (NVIDIA's desktop drivers, the screen
    /// and memory checks).
    /// </summary>
    public static bool HasBattery =>
        GetPwrCapabilities(out var power) && power.SystemBatteriesPresent != 0 && power.BatteriesAreShortTerm == 0;

    /// <summary>Running on its battery right now, the charger unplugged (or a desktop on its UPS, the mains cut).</summary>
    public static bool OnBattery =>
        System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;

    /// <summary>
    /// Whether hibernation is on, as Windows itself has it (its file is there), or null if
    /// Windows does not say. The registry's HibernateEnabled can be missing, and then means nothing.
    /// </summary>
    public static bool? HibernationOn => GetPwrCapabilities(out var power) ? power.HiberFilePresent != 0 : null;

    public static string ProcessorName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "";
    }

    /// <summary>The processor's family, model and stepping as Windows has them ("Intel64 Family 6 Model 183 Stepping 1").</summary>
    public static string ProcessorIdentifier()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("Identifier") as string)?.Trim() ?? "";
    }

    /// <summary>The microcode revision the processor runs, as Windows read it at start-up; null if not given.</summary>
    public static uint? MicrocodeRevision()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return key?.GetValue("Update Revision") is byte[] { Length: >= 4 } value ? HardwareRules.MicrocodeRevision(value) : null;
    }

    /// <summary>Windows started from UEFI firmware, rather than a legacy BIOS.</summary>
    public static bool UefiFirmware() => GetFirmwareType(out int type) && type == FirmwareTypeUefi;

    /// <summary>Secure Boot on. The key is missing on a legacy BIOS; any user may read it.</summary>
    public static bool SecureBootOn()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        return key?.GetValue("UEFISecureBootEnabled") is int on && on != 0;
    }

    /// <summary>The TPM's version: 2 for a TPM 2.0, 1 for a 1.2, 0 for none, one switched off, or its service stopped.</summary>
    public static int TpmVersion() => Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<TpmDeviceInfo>(), out var info) == 0 ? (int)info.TpmVersion : 0;

    /// <summary>
    /// A Ryzen X3D with the 3D cache on one of its two dies (7900X3D, 7950X3D, 9900X3D,
    /// 9950X3D): its level-3 caches differ in size. Games must stay on the cache die, which
    /// AMD's driver arranges through Game Mode and the Balanced plan.
    /// </summary>
    public static bool IsDualDieX3D()
    {
        // Ryzen AI 300 also has two level-3 cache sizes (Zen 5 and Zen 5c cores): the name decides.
        var name = ProcessorName();
        if (!name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || !name.Contains("X3D", StringComparison.OrdinalIgnoreCase)) return false;
        const int RelationCache = 2;
        uint length = 0;
        GetLogicalProcessorInformationEx(RelationCache, IntPtr.Zero, ref length);
        if (length == 0) return false;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformationEx(RelationCache, buffer, ref length)) return false;
            var l3Sizes = new HashSet<uint>();
            for (int offset = 0; offset < length;)
            {
                // SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX: Relationship, Size, then CACHE_RELATIONSHIP
                // (Level at +8, CacheSize at +12).
                int size = Marshal.ReadInt32(buffer, offset + 4);
                if (size <= 0) break;
                if (Marshal.ReadByte(buffer, offset + 8) == 3) l3Sizes.Add((uint)Marshal.ReadInt32(buffer, offset + 12));
                offset += size;
            }
            return l3Sizes.Count > 1;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The active power plan, or null if Windows does not say.</summary>
    public static Guid? ActivePowerPlan()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var pointer) != 0) return null;
        try
        {
            return Marshal.PtrToStructure<Guid>(pointer);
        }
        finally
        {
            LocalFree(pointer);
        }
    }

    /// <summary>The Xbox Game Bar, installed for this user (AMD's X3D driver relies on it to spot games).</summary>
    public static bool GameBarInstalled() => PackageInstalled("Microsoft.XboxGamingOverlay_8wekyb3d8bbwe");

    /// <summary>A Store app (by package family) installed for this user.</summary>
    public static bool PackageInstalled(string family)
    {
        uint count = 0, bufferLength = 0;
        int result = GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref bufferLength, IntPtr.Zero);
        return result is 0 or 122 && count > 0; // 122: buffer too small, meaning there is at least one
    }

    public static bool GameModeOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar");
        return key?.GetValue("AutoGameModeEnabled") is not 0; // absent means on
    }

    /// <summary>AMD's "3D V-Cache Performance Optimizer" (ACPI\AMDI0101): null if absent, else whether it works.</summary>
    public static bool? VCacheOptimizerWorks()
    {
        using var searcher = new ManagementObjectSearcher("SELECT ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID LIKE 'ACPI\\\\AMDI0101%'");
        using var results = searcher.Get();
        var device = results.Cast<ManagementBaseObject>().FirstOrDefault();
        if (device is null) return null;
        using (device)
            return Convert.ToUInt32(device["ConfigManagerErrorCode"] ?? 1u) == 0;
    }

    /// <summary>
    /// Whether the folder's disk is a spinning one (it "incurs a seek penalty"), or null if the
    /// disk does not say (some USB and RAID controllers).
    /// </summary>
    public static bool? OnHardDisk(string folder)
    {
        var volumePath = new char[512];
        if (!GetVolumePathNameW(folder, volumePath, (uint)volumePath.Length)) return null;
        var volumeName = new char[64];
        if (!GetVolumeNameForVolumeMountPointW(new string(volumePath).TrimEnd('\0'), volumeName, (uint)volumeName.Length)) return null;
        var volume = new string(volumeName).TrimEnd('\0').TrimEnd('\\'); // \\?\Volume{…}

        // No access rights asked: this query needs none.
        using var handle = CreateFileW(volume, 0, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        const uint QueryProperty = 0x2D1400; // IOCTL_STORAGE_QUERY_PROPERTY
        var query = new PropertyQuery { PropertyId = 7 }; // StorageDeviceSeekPenaltyProperty, standard query
        if (!DeviceIoControl(handle, QueryProperty, ref query, (uint)Marshal.SizeOf<PropertyQuery>(),
                out SeekPenalty answer, (uint)Marshal.SizeOf<SeekPenalty>(), out _, IntPtr.Zero))
            return null;
        return answer.IncursSeekPenalty != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyQuery
    {
        public int PropertyId, QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SeekPenalty
    {
        public uint Version, Size;
        public byte IncursSeekPenalty;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint length);

    [DllImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint PowerGetActiveScheme(IntPtr rootPowerKey, out IntPtr scheme);

    // SYSTEM_POWER_CAPABILITIES (winnt.h), 76 bytes: only its hibernation and battery fields are read.
    [StructLayout(LayoutKind.Explicit, Size = 76)]
    struct PowerCapabilities
    {
        [FieldOffset(8)] public byte HiberFilePresent;
        [FieldOffset(30)] public byte SystemBatteriesPresent;
        [FieldOffset(31)] public byte BatteriesAreShortTerm;
    }

    [DllImport("powrprof.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool GetPwrCapabilities(out PowerCapabilities capabilities);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr LocalFree(IntPtr memory);

    const int FirmwareTypeUefi = 2;

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFirmwareType(out int firmwareType);

    // TPM_DEVICE_INFO (tbs.h): four 32-bit fields.
    [StructLayout(LayoutKind.Sequential)]
    struct TpmDeviceInfo
    {
        public uint StructVersion, TpmVersion, TpmInterfaceType, TpmImpRevision;
    }

    // Any user may call it; it fails (TBS_E_TPM_NOT_FOUND) when there is no TPM.
    [DllImport("tbs.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint Tbsi_GetDeviceInfo(uint size, out TpmDeviceInfo info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint bufferLength, IntPtr buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetVolumePathNameW(string path, [Out] char[] volumePath, uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetVolumeNameForVolumeMountPointW(string mountPoint, [Out] char[] volumeName, uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern SafeFileHandle CreateFileW(string fileName, uint access, FileShare share, IntPtr security,
        FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref PropertyQuery input, uint inputSize,
        out SeekPenalty output, uint outputSize, out uint returned, IntPtr overlapped);
}
