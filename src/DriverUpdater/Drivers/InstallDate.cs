using System.Runtime.InteropServices;

namespace DriverUpdater.Drivers;

/// <summary>
/// When a device last got a driver, as Windows notes it (DEVPKEY_Device_InstallDate): it changes with
/// each update of the driver and each return to the previous one, whichever program made it.
/// </summary>
public static class InstallDate
{
    const uint FileTime = 0x10; // DEVPROP_TYPE_FILETIME

    public static DateTime? Of(string deviceId)
    {
        var key = new PropertyKey { Category = new("83da6326-97a6-4088-9453-a1923f573b29"), Id = 100 };
        uint size = sizeof(long);
        return CM_Locate_DevNodeW(out uint device, deviceId, 0) == 0
               && CM_Get_DevNode_PropertyW(device, in key, out uint type, out long time, ref size, 0) == 0
               && type == FileTime && time > 0
            ? DateTime.FromFileTime(time)
            : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid Category;
        public uint Id;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint CM_Locate_DevNodeW(out uint device, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint CM_Get_DevNode_PropertyW(uint device, in PropertyKey key, out uint type, out long value, ref uint size, uint flags);
}
