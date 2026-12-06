using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Core;

internal sealed class DeviceSet : SafeHandleZeroOrMinusOneIsInvalid
{
    public DeviceSet() : base(true) {}
    protected override bool ReleaseHandle() => Win32.SetupDiDestroyDeviceInfoList(handle);
}

[StructLayout(LayoutKind.Sequential)]
internal struct Node
{
    public uint Size;
    public Guid ClassGuid;
    public uint DevInst;
    public nuint Reserved;
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct PropertyKey(Guid format, uint id)
{
    public readonly Guid Format = format;
    public readonly uint Id = id;
}

// Apenas Windows x64/ARM64. Os buffers pertencem ao chamador, o conjunto ao SafeHandle.
internal static class Win32
{
    internal const uint DIGCF_ALLCLASSES = 4, DIGCF_PRESENT = 2;
    const string Setup = "setupapi.dll";
    [DllImport(Setup, SetLastError=true, ExactSpelling=true)]
    internal static extern DeviceSet SetupDiGetClassDevsW(nint cls, nint enumerator, nint parent, uint flags);
    [DllImport(Setup)]
    internal static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport(Setup, SetLastError=true)]
    internal static extern bool SetupDiEnumDeviceInfo(DeviceSet set, uint index, ref Node node);
    [DllImport(Setup, SetLastError=true, ExactSpelling=true)]
    internal static extern bool SetupDiGetDeviceInstanceIdW(DeviceSet set, ref Node node,
        [Out] byte[]? bytes, uint chars, out uint requiredChars);
    [DllImport(Setup, SetLastError=true, ExactSpelling=true)]
    internal static extern bool SetupDiGetDevicePropertyW(DeviceSet set, ref Node node, in PropertyKey key,
        out uint type, [Out] byte[]? bytes, uint capacity, out uint needed, uint flags);
    [DllImport(Setup, SetLastError=true, ExactSpelling=true)]
    internal static extern bool SetupDiGetDeviceRegistryPropertyW(DeviceSet set, ref Node node, uint property,
        out uint type, [Out] byte[]? bytes, uint capacity, out uint needed);
    [DllImport("cfgmgr32.dll", ExactSpelling=true)]
    internal static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);
    [DllImport("kernel32.dll", SetLastError=true)]
    internal static extern bool IsWow64Process2(nint process, out ushort processMachine, out ushort nativeMachine);
    [DllImport("kernel32.dll")]
    internal static extern bool GetProductInfo(int major, int minor, int spMajor, int spMinor, out uint sku);
}
