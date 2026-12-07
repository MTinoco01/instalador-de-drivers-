using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Core;

// A memória do contador só é liberada depois que o Windows termina os callbacks.
internal sealed class DirectWatch : SafeHandleZeroOrMinusOneIsInvalid
{
    sealed class Counter { public long Value; }
    readonly Counter counter=new();
    GCHandle context;
    delegate uint Notify(nint registration,nint state,uint action,nint data,uint length);
    static readonly Notify Callback=Changed;
    static uint Changed(nint registration,nint state,uint action,nint data,uint length)
    {
        var c=(Counter)GCHandle.FromIntPtr(state).Target!;
        Interlocked.Increment(ref c.Value);
        return 0;
    }
    [DllImport("cfgmgr32.dll",ExactSpelling=true)]
    static extern uint CM_Register_Notification(byte[] filter,nint state,Notify callback,out nint registration);
    [DllImport("cfgmgr32.dll",ExactSpelling=true)]
    static extern uint CM_Unregister_Notification(nint registration);
    internal DirectWatch(string? instance):base(true)
    {
        // CM_NOTIFY_FILTER tem quatro DWORDs e uma união de 200 WCHAR.
        byte[] filter=new byte[416];
        BitConverter.GetBytes(filter.Length).CopyTo(filter,0);
        if(instance==null) filter[4]=1;
        else
        {
            if(instance.Length is 0 or >=200 || instance.Contains('\0'))throw new ArgumentException("Instância inválida.");
            filter[8]=2;
            Encoding.Unicode.GetBytes(instance).CopyTo(filter,16);
        }
        context=GCHandle.Alloc(counter);
        uint cr=CM_Register_Notification(filter,GCHandle.ToIntPtr(context),Callback,out var registration);
        if(cr!=0){context.Free();throw new InvalidOperationException($"CM_Register_Notification · CONFIGRET 0x{cr:X8}");}
        SetHandle(registration);
    }
    internal ulong Revision()=>(ulong)Interlocked.Read(ref counter.Value);
    protected override bool ReleaseHandle()
    {
        if(CM_Unregister_Notification(handle)!=0)return false;
        context.Free();return true;
    }
}

internal static class Authenticode
{
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoW {public uint Size;public nint Path,Handle,Subject;}
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public nint Policy,Sip;
        public uint Ui,Revocation,Choice;
        public nint File;
        public uint StateAction;
        public nint State,Url;
        public uint Flags,Context;
        public nint Signature;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(nint owner,ref Guid action,ref TrustData data);
    internal static unsafe void Verify(string path)
    {
        string full=System.IO.Path.GetFullPath(path);
        using var locked=File.OpenRead(full);
        Guid action=new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed(char* name=full)
        {
            var file=new FileInfoW{Size=(uint)sizeof(FileInfoW),Path=(nint)name,Handle=locked.SafeFileHandle.DangerousGetHandle()};
            var data=new TrustData{Size=(uint)sizeof(TrustData),Ui=2,Revocation=1,Choice=1,File=(nint)(&file),StateAction=1,Flags=0x80|0x2000};
            try
            {
                int status=WinVerifyTrust(-1,ref action,ref data);
                if(status!=0)throw new CryptographicException($"WinVerifyTrust 0x{status:X8} · assinatura não confirmada.");
            }
            finally {data.StateAction=2;WinVerifyTrust(-1,ref action,ref data);GC.KeepAlive(locked);}
        }
    }
}
