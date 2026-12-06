using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Core;

public sealed partial class DeviceWatch : SafeHandleZeroOrMinusOneIsInvalid
{
    private DeviceWatch() : base(true) {}
    const DllImportSearchPath Search = DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32;

    [LibraryImport("NativeBridge.dll",StringMarshalling=StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(Search)]
    private static partial uint WatchOpen(string? instance,out nint result);
    [LibraryImport("NativeBridge.dll")]
    [DefaultDllImportSearchPaths(Search)]
    private static partial ulong WatchRevision(DeviceWatch watch);
    [LibraryImport("NativeBridge.dll")]
    [DefaultDllImportSearchPaths(Search)]
    private static partial uint WatchClose(nint watch);

    public static DeviceWatch Open(string? instance = null)
    {
        var watch = new DeviceWatch();
        uint cr = WatchOpen(instance,out var ptr);
        if (cr != 0) { watch.Dispose(); throw new InvalidOperationException($"CM_Register_Notification · CONFIGRET 0x{cr:X8}"); }
        watch.SetHandle(ptr);
        return watch;
    }
    public ulong Revision() => WatchRevision(this);
    protected override bool ReleaseHandle() => WatchClose(handle) == 0;
}
