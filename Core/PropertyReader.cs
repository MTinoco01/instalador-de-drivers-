using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using static Core.Win32;

namespace Core;

internal sealed class PropertyReader(DeviceSet set, Node current)
{
    const uint String = 0x12, StringList = 0x2012, UInt32 = 7, NtStatus = 0x18,
        FileTime = 0x10, GuidType = 0x0d, Boolean = 0x11;
    static readonly Guid Basic = new("a45c254e-df1c-4efd-8020-67d146a850e0"),
        Driver = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6"),
        State = new("4340a6c5-93fa-4706-972c-7b648008a5a7"),
        Extra = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),
        Container = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c");
    Node node = current;
    readonly List<Issue> issues = [];
    readonly Dictionary<string,string> sources = new();

    delegate bool Fetch(byte[]? bytes, uint size, out uint needed, out uint type);

    static (byte[] Data, uint Type) Read(Fetch fetch, int unit = 1)
    {
        byte[]? buffer = null;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            bool ok = fetch(buffer, (uint)((buffer?.Length ?? 0) / unit), out var needed, out var type);
            int error = ok ? 0 : Marshal.GetLastPInvokeError();
            if (!ok && error != 122) throw new Win32Exception(error);
            if (needed > 1048576 / unit) throw new InvalidDataException();
            int size = checked((int)needed * unit);
            if (ok)
            {
                if (size > (buffer?.Length ?? 0)) throw new InvalidDataException();
                return (buffer is null ? [] : size == buffer.Length ? buffer : buffer[..size], type);
            }
            if (size == 0) throw new InvalidDataException();
            buffer = new byte[size];
        }
        throw new Win32Exception(122);
    }

    public string Instance()
    {
        var data = Read((byte[]? b,uint n,out uint required,out uint type) =>
        {
            type = 0;
            return SetupDiGetDeviceInstanceIdW(set,ref node,b,n,out required);
        },2);
        string id = Codec.Text(data.Data);
        return id.Length > 0 ? id : throw new InvalidDataException();
    }

    T Get<T>(string field, Guid group, uint pid, uint expected, Func<byte[],T> decode, T missing,
             uint? legacy = null)
    {
        var key = new PropertyKey(group,pid);
        for (int pass = 0; pass < (legacy.HasValue ? 2 : 1); pass++)
        {
            bool fallback = pass == 1;
            try
            {
                var value = fallback
                    ? Read((byte[]? b,uint n,out uint need,out uint type) =>
                        SetupDiGetDeviceRegistryPropertyW(set,ref node,legacy!.Value,out type,b,n,out need))
                    : Read((byte[]? b,uint n,out uint need,out uint type) =>
                        SetupDiGetDevicePropertyW(set,ref node,in key,out type,b,n,out need,0));
                if (value.Type != (fallback ? 7u : expected)) throw new InvalidDataException();
                T result = decode(value.Data);
                sources[field] = fallback ? $"SPDRP/{legacy}" : $"DEVPROP/{group:B}/{pid}";
                return result;
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1168 || (fallback && e.NativeErrorCode == 13)) {}
            catch (Win32Exception e) { issues.Add(new(field,"WIN32",unchecked((uint)e.NativeErrorCode))); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException)
            { issues.Add(new(field,"DATA",1)); }
        }
        return missing;
    }
    string? S(string field, Guid group, uint id) => Get<string?>(field,group,id,String,Codec.Text,null);
    uint? U(string field, Guid group, uint id, uint type = UInt32) =>
        Get<uint?>(field,group,id,type,b => b.Length == 4 ? BitConverter.ToUInt32(b) : throw new InvalidDataException(),null);
    static long? Date(byte[] b)
    {
        if (b.Length != 8) throw new InvalidDataException();
        long raw = BitConverter.ToInt64(b);
        _ = DateTime.FromFileTimeUtc(raw);
        return raw;
    }
    public Device ReadDevice(string id)
    {
        uint cr = CM_Get_DevNode_Status(out var status,out var problem,node.DevInst,0);
        sources["InstanceId"] = "SetupDiGetDeviceInstanceIdW";
        sources["ClassGuid"] = "SP_DEVINFO_DATA";
        sources["ConfigRet"] = "CM_Get_DevNode_Status";
        sources["Presence"] = "DIGCF_ALLCLASSES / DIGCF_PRESENT / IsPresent";
        if (cr == 0) sources["DevNodeStatus"] = sources["RawProblem"] = "CM_Get_DevNode_Status";
        return new Device
        {
            InstanceId=id, ClassGuid=node.ClassGuid, Sources=sources, Issues=issues,
            ConfigRet=cr, DevNodeStatus=cr == 0 ? status : null, RawProblem=cr == 0 ? problem : null,
            FriendlyName=S("FriendlyName",Basic,14), Description=S("Description",Basic,2),
            BusDescription=S("BusDescription",Extra,4), ClassName=S("ClassName",Basic,9),
            Manufacturer=S("Manufacturer",Basic,13), Service=S("Service",Basic,6),
            Enumerator=S("Enumerator",Basic,24), Capabilities=U("Capabilities",Basic,17),
            HardwareIds=Get("HardwareIds",Basic,3,StringList,Codec.Multi,Array.Empty<string>(),1),
            CompatibleIds=Get("CompatibleIds",Basic,4,StringList,Codec.Multi,Array.Empty<string>(),2),
            Locations=Get("Locations",Basic,37,StringList,Codec.Multi,Array.Empty<string>()),
            ContainerId=Get<Guid?>("ContainerId",Container,2,GuidType,b=>new Guid(b),null),
            Parent=S("Parent",State,8), PropertyProblem=U("PropertyProblem",State,3),
            ProblemStatusNt=U("ProblemStatusNt",State,12,NtStatus),
            ReportedPresent=Get<bool?>("ReportedPresent",Extra,5,Boolean,b=>b switch
                { [0] => false, [255] => true, _ => throw new InvalidDataException() },null),
            DriverFileTime=Get<long?>("DriverFileTime",Driver,2,FileTime,Date,null),
            DriverVersion=S("DriverVersion",Driver,3), InfPath=S("InfPath",Driver,5),
            InfSection=S("InfSection",Driver,6), MatchingDeviceId=S("MatchingDeviceId",Driver,8),
            Provider=S("Provider",Driver,9), DriverRank=U("DriverRank",Driver,14)
        };
    }
}
