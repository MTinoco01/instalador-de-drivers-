using System.Runtime.InteropServices;

namespace Ui;

static class Nvidia
{
    const string Dll="nvml.dll";
    [StructLayout(LayoutKind.Sequential)] struct Memory {public ulong Total,Free,Used;}
    [StructLayout(LayoutKind.Sequential)] struct Utilization {public uint Gpu,Memory;}
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out nint gpu);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(nint gpu,int sensor,out uint temp);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetClockInfo(nint gpu,int type,out uint clock);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerUsage(nint gpu,out uint power);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMemoryInfo(nint gpu,out Memory memory);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(nint gpu,out Utilization usage);
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(nint gpu,out ulong reasons);
    static readonly Lazy<nint> Device=new(()=>{
        if(nvmlInit_v2()!=0)return 0;
        AppDomain.CurrentDomain.ProcessExit+=(_,_)=>nvmlShutdown();
        return nvmlDeviceGetHandleByIndex_v2(0,out var gpu)==0?gpu:0;
    });
    [DllImport(Dll),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanSpeed(nint gpu,out uint speed);
    public static bool Read(double?[] fields,out bool? thermal,out uint? busy)
    {
        thermal=null;busy=null;
        try{
            var gpu=Device.Value;if(gpu==0)return false;
            if(nvmlDeviceGetTemperature(gpu,0,out var t)==0)fields[0]=t;
            if(nvmlDeviceGetClockInfo(gpu,0,out var c)==0)fields[1]=c;
            if(nvmlDeviceGetMemoryInfo(gpu,out var m)==0){fields[2]=m.Used/1048576d;fields[3]=m.Total/1048576d;}
            if(nvmlDeviceGetPowerUsage(gpu,out var p)==0)fields[4]=p/1000d;
            if(nvmlDeviceGetUtilizationRates(gpu,out var u)==0)busy=u.Gpu;
            if(nvmlDeviceGetCurrentClocksThrottleReasons(gpu,out var mask)==0){
                thermal=(mask&0x60)!=0;
                if(fields.Length>6)fields[6]=(mask&4)!=0?1:0;
            }
            try{if(fields.Length>5&&nvmlDeviceGetFanSpeed(gpu,out var fan)==0)fields[5]=fan;}catch(EntryPointNotFoundException){}
            return fields.Any(v=>v.HasValue);
        }catch(Exception e) when(e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException){return false;}
    }
}
