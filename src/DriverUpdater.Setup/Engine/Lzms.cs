#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DriverUpdater.Setup;

/// <summary>
/// LZMS, the strongest compression Windows has built in (cabinet.dll, since Windows 8): well under a zip's size, with
/// nothing to ship. build/pack.ps1 compiles this very file to pack the app: it names all it uses.
/// </summary>
public static class Lzms
{
    const uint Algorithm = 5, BlockSizeSetting = 1;
    const uint BlockSize = 64 << 20; // the largest allowed: what repeats across the app is found

    public static byte[] Compress(byte[] data)
    {
        if (!CreateCompressor(Algorithm, IntPtr.Zero, out var handle)) throw new Win32Exception();
        try
        {
            var block = BlockSize;
            if (!SetCompressorInformation(handle, BlockSizeSetting, ref block, (UIntPtr)sizeof(uint))) throw new Win32Exception();
            // The first call, without a buffer, only gives the size of the one to bring.
            Compress(handle, data, (UIntPtr)(uint)data.Length, null, UIntPtr.Zero, out var size);
            var packed = new byte[(int)size];
            if (!Compress(handle, data, (UIntPtr)(uint)data.Length, packed, size, out size)) throw new Win32Exception();
            Array.Resize(ref packed, (int)size);
            return packed;
        }
        finally
        {
            CloseCompressor(handle);
        }
    }

    public static byte[] Decompress(byte[] packed)
    {
        if (!CreateDecompressor(Algorithm, IntPtr.Zero, out var handle)) throw new Win32Exception();
        try
        {
            Decompress(handle, packed, (UIntPtr)(uint)packed.Length, null, UIntPtr.Zero, out var size);
            var data = new byte[(int)size];
            if (!Decompress(handle, packed, (UIntPtr)(uint)packed.Length, data, size, out _)) throw new Win32Exception();
            return data;
        }
        finally
        {
            CloseDecompressor(handle);
        }
    }

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateCompressor(uint algorithm, IntPtr allocation, out IntPtr handle);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetCompressorInformation(IntPtr handle, uint setting, ref uint value, UIntPtr size);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool Compress(IntPtr handle, byte[] data, UIntPtr dataSize, byte[]? packed, UIntPtr packedRoom, out UIntPtr packedSize);

    [DllImport("cabinet.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseCompressor(IntPtr handle);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateDecompressor(uint algorithm, IntPtr allocation, out IntPtr handle);

    [DllImport("cabinet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool Decompress(IntPtr handle, byte[] packed, UIntPtr packedSize, byte[]? data, UIntPtr room, out UIntPtr dataSize);

    [DllImport("cabinet.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseDecompressor(IntPtr handle);
}
