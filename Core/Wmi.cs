using System.Management;

namespace Core;

public record Observation(string Source, DateTimeOffset Utc, string? InstanceId,
    Dictionary<string,object?> Values, Issue? Error);

public static class Wmi
{
    // Consultas locais por classe. Valores nulos e duplicados continuam observáveis.
    static readonly Dictionary<string,string> Fields = new()
    {
        ["Win32_PnPEntity"]="PNPDeviceID,DeviceID,Name,HardwareID,CompatibleID,ConfigManagerErrorCode,Present,Status,Service,Manufacturer,ClassGuid",
        ["Win32_PnPSignedDriver"]="DeviceID,InfName,DriverDate,DriverVersion,DriverProviderName,IsSigned,Signer,Manufacturer",
        ["Win32_ComputerSystem"]="Manufacturer,Model,SystemSKUNumber",
        ["Win32_ComputerSystemProduct"]="Vendor,Name,Version,SKUNumber"
    };
    public static async Task<Observation[]> CollectAsync(CancellationToken cancel)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        return await Task.Run(()=>Read(deadline.Token),deadline.Token)
            .WaitAsync(TimeSpan.FromSeconds(21),cancel).ConfigureAwait(false);
    }
    static Observation[] Read(CancellationToken cancel)
    {
        var output=new List<Observation>();
        foreach (var (name,fields) in Fields)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                using var search=new ManagementObjectSearcher(@"root\cimv2",$"SELECT {fields} FROM {name}");
                search.Options.Timeout=TimeSpan.FromSeconds(4);
                search.Options.ReturnImmediately=true;
                search.Options.Rewindable=false;
                using var result=search.Get();
                foreach (ManagementObject row in result)
                using (row)
                {
                    cancel.ThrowIfCancellationRequested();
                    var values=fields.Split(',').ToDictionary(k=>k,k=>(object?)row[k]);
                    var id=(values.GetValueOrDefault("PNPDeviceID") ?? values.GetValueOrDefault("DeviceID")) as string;
                    output.Add(new(name,DateTimeOffset.UtcNow,id,values,null));
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                var issue=e is ManagementException m
                    ? new Issue(name,"WBEM",unchecked((uint)m.ErrorCode))
                    : new Issue(name,"HRESULT",unchecked((uint)e.HResult));
                output.Add(new(name,DateTimeOffset.UtcNow,null,new(),issue));
            }
        }
        return output.ToArray();
    }
}

