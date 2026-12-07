using Core;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static ScannerCases;

internal static class NativeCases
{
    public static void Run(string root)
    {
        var dll=NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,"NativeBridge.dll"));
        try
        {
            foreach(var symbol in new[]{"WatchOpen","WatchRevision","WatchClose","VerifyFile","VerifyMember",
                "HashFile256","RestorePoint","BindExact","RollbackPrevious","InstallPackage","IsolatedExtract"})
                Check(NativeLibrary.TryGetExport(dll,symbol,out _),"ABI "+symbol);
        }
        finally {NativeLibrary.Free(dll);}
        string file=Path.Combine(root,"amostra-sem-assinatura.exe");
        foreach(int size in new[]{0,3,32768,65537})
        {
            byte[] bytes=RandomNumberGenerator.GetBytes(size);
            File.WriteAllBytes(file,bytes);
            Check(NativeTrust.Sha(file)==Convert.ToHexStringLower(SHA256.HashData(bytes)),"BCrypt "+size);
        }
        Reject<CryptographicException>(()=>NativeTrust.FileSignature(file));
        Reject<CryptographicException>(()=>NativeTrust.Sha(Path.Combine(root,"inexistente")));
        for(int i=0;i<5;i++)
        {
            using var watch=DeviceWatch.Open();
            ulong before=watch.Revision();
            Check(watch.Revision()>=before,"contador de notificações");
        }
        Console.WriteLine("ABI, BCrypt, rejeição de arquivo sem assinatura e monitor PnP OK");
    }
}
