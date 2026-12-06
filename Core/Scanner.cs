using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using static Core.Win32;

namespace Core;

public static class Scanner
{
    internal static Presence Resolve(bool all, bool present, bool? reported, bool uncertain)
        => uncertain || !all || (reported.HasValue && reported != present)
            ? Presence.Unknown : present ? Presence.Present : Presence.Absent;

    static Host Machine()
    {
        if (!IsWow64Process2(-1,out _,out ushort machine)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        string arch = machine switch { 0x8664 => "x64", 0xaa64 => "arm64", _ => throw new PlatformNotSupportedException() };
        var v = Environment.OSVersion.Version;
        return new(arch,v.ToString(),GetProductInfo(v.Major,v.Minor,0,0,out var sku) ? sku : null);
    }

    public static Snapshot Scan(CancellationToken cancel = default, Func<ulong>? eventCounter = null)
    {
        if (Marshal.SizeOf<Node>() != 32 || Marshal.SizeOf<PropertyKey>() != 20)
            throw new PlatformNotSupportedException("Layout Win32 incompatível.");
        var start = DateTimeOffset.UtcNow;
        var host = Machine();
        var generation = Guid.NewGuid();
        var issues = new List<Issue>();
        ulong? before = eventCounter?.Invoke();
        var all = Enumerate(false,issues,cancel);
        var present = Enumerate(true,issues,cancel);
        bool unstable = before != eventCounter?.Invoke() || issues.Count != 0;
        if (unstable) issues.Add(new("Presence","SNAPSHOT",1));
        var devices = new List<Device>();
        foreach (string id in all.Keys.Union(present.Keys,StringComparer.OrdinalIgnoreCase))
        {
            bool installed = all.TryGetValue(id,out var a);
            bool connected = present.TryGetValue(id,out var p);
            var d = (p ?? a)!;
            d.InAll = installed;
            d.InPresent = connected;
            bool changed = installed && connected &&
                (a!.ReportedPresent == false || a.InfPath != d.InfPath || a.DriverVersion != d.DriverVersion ||
                 a.DriverFileTime != d.DriverFileTime || a.ClassGuid != d.ClassGuid ||
                 a.InfSection != d.InfSection || a.Provider != d.Provider || a.ConfigRet != d.ConfigRet ||
                 !a.HardwareIds.SequenceEqual(d.HardwareIds,StringComparer.OrdinalIgnoreCase) ||
                 !a.CompatibleIds.SequenceEqual(d.CompatibleIds,StringComparer.OrdinalIgnoreCase) ||
                 a.ActiveProblem != d.ActiveProblem);
            bool removed = d.Issues.Any(i => i.Domain == "WIN32" && i.Code is 433 or 1167 or 0xe000020b);
            d.Presence = Resolve(installed,connected,d.ReportedPresent,
                unstable || changed || removed || (connected && d.ConfigRet == 13) ||
                (connected && d.ActiveProblem == 45));
            if (d.Presence == Presence.Unknown) d.Issues.Add(new("Presence","SNAPSHOT",2));
            if (d.ConfigRet != 0 && !(d.Presence == Presence.Absent && d.ConfigRet == 13))
                d.Issues.Add(new("DevNodeStatus","CONFIGRET",d.ConfigRet));
            devices.Add(d);
        }
        cancel.ThrowIfCancellationRequested();
        return new(generation,start,DateTimeOffset.UtcNow,host,devices.ToArray(),issues);
    }

    static Dictionary<string,Device> Enumerate(bool connected,List<Issue> issues,CancellationToken cancel)
    {
        var rows = new Dictionary<string,Device>(StringComparer.OrdinalIgnoreCase);
        using var set = SetupDiGetClassDevsW(0,0,0,DIGCF_ALLCLASSES | (connected ? DIGCF_PRESENT : 0));
        if (set.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        for (uint index=0; ;index++)
        {
            cancel.ThrowIfCancellationRequested();
            var node = new Node { Size=(uint)Marshal.SizeOf<Node>() };
            if (!SetupDiEnumDeviceInfo(set,index,ref node))
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == 259) return rows;
                throw new Win32Exception(error);
            }
            var reader = new PropertyReader(set,node);
            try
            {
                var id = reader.Instance();
                if (!rows.TryAdd(id,reader.ReadDevice(id))) issues.Add(new("InstanceId","SNAPSHOT",3));
            }
            catch (Win32Exception e) { issues.Add(new("InstanceId","WIN32",unchecked((uint)e.NativeErrorCode))); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException)
            { issues.Add(new("InstanceId","DATA",1)); }
        }
    }
}

