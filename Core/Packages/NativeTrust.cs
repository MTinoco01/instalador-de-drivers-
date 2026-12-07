using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Core;

public static class NativeTrust
{
    const DllImportSearchPath Safe=DllImportSearchPath.ApplicationDirectory|DllImportSearchPath.System32;
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(Safe)]
    static extern int VerifyFile(string path);
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(Safe)]
    static extern int VerifyMember(string cat,string path);
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(Safe)]
    static extern int HashFile256(string path,[Out] byte[] hash);
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(Safe)]
    internal static extern int RestorePoint(string label,ref long sequence,bool finish);
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(Safe)]
    internal static extern int BindExact(string id,string published,string section,bool recovery,out bool reboot);
    static void Require(int result,string domain)
    {
        if(result!=0) throw new CryptographicException($"{domain} 0x{result:X8}");
    }
    public static string Sha(string file)
    {
        byte[] hash=new byte[32];Require(HashFile256(file,hash),"BCrypt");return Convert.ToHexStringLower(hash);
    }
    public static void FileSignature(string path)
    {
        if(File.Exists(Path.Combine(AppContext.BaseDirectory,"NativeBridge.dll"))) Require(VerifyFile(path),"WinVerifyTrust");
        else Authenticode.Verify(path);
    }
    public static void Package(string root,string cat)
    {
        var files=Archives.Files(root);
        if(files.Count(p=>p.EndsWith(".cat",StringComparison.OrdinalIgnoreCase))!=1 ||
            files.Count(p=>p.EndsWith(".inf",StringComparison.OrdinalIgnoreCase))!=1)
            throw new InvalidDataException("É necessário um pacote isolado com um INF e um CAT.");
        FileSignature(cat);
        foreach(string path in files)
            if(!path.Equals(cat,StringComparison.OrdinalIgnoreCase)) Require(VerifyMember(cat,path),"Catálogo de driver · "+Path.GetFileName(path));
    }
}

