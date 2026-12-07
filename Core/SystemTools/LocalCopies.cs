using System.ComponentModel;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Core;

public record CopyManifest(string Published,string Original,string Sha256,DateTimeOffset CreatedUtc,Dictionary<string,string> Files);
public static class LocalCopies
{
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool SetupGetInfDriverStoreLocationW(string file,nint platform,string? locale,StringBuilder output,uint capacity,out uint required);
    public static string Root=>Path.Combine(Storage.UserRoot,"Copias");
    public static string Locate(string? published)
    {
        if(published==null || !Regex.IsMatch(published,@"\Aoem[0-9]{1,8}\.inf\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Selecione um dispositivo com INF OEM publicado.");
        string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string source=Path.Combine(windows,"INF",published);
        var buffer=new StringBuilder(32768);
        if(!SetupGetInfDriverStoreLocationW(source,0,null,buffer,(uint)buffer.Capacity,out _))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        string actual=Path.GetFullPath(buffer.ToString());
        string store=Path.Combine(Environment.SystemDirectory,"DriverStore","FileRepository")+Path.DirectorySeparatorChar;
        if(!actual.StartsWith(store,StringComparison.OrdinalIgnoreCase) || !actual.EndsWith(".inf",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Localização do INF inesperada.");
        Archives.Ordinary(actual);
        if(Archives.Sha(source)!=Archives.Sha(actual))throw new InvalidDataException("O INF publicado mudou ou diverge do original.");
        return actual;
    }
    static Dictionary<string,string> HashFiles(string dir)=>Archives.Files(dir).ToDictionary(
        p=>Path.GetRelativePath(dir,p).Replace('\\','/'),Archives.Sha,StringComparer.OrdinalIgnoreCase);
    public static string Export(string published,string? destination=null)
    {
        string inf=Locate(published),source=Path.GetDirectoryName(inf)!;
        var hashes=HashFiles(source);
        string root=destination??Root;
        Directory.CreateDirectory(root);Archives.Ordinary(root);
        string id=Guid.NewGuid().ToString("N");
        string temp=Path.Combine(root,"partial-"+id);
        string final=Path.Combine(root,Path.GetFileNameWithoutExtension(published)+"-"+id);
        Directory.CreateDirectory(temp);
        try
        {
            string zip=Path.Combine(temp,"driver.zip");
            Archives.Pack(source,zip);
            var info=new CopyManifest(published,Path.GetFileName(inf),Archives.Sha(zip),DateTimeOffset.UtcNow,hashes);
            Manifests.Atomic(Path.Combine(temp,"manifest.json"),JsonSerializer.SerializeToUtf8Bytes(info));
            Verify(temp);
            if(!StringComparer.OrdinalIgnoreCase.Equals(Locate(published),inf))throw new IOException("Vínculo alterado durante a cópia.");
            Directory.Move(temp,final);
            return final;
        }
        catch{if(Directory.Exists(temp))Directory.Delete(temp,true);throw;}
    }
    public static CopyManifest Verify(string folder)
    {
        string zip=Path.Combine(folder,"driver.zip"),manifest=Path.Combine(folder,"manifest.json");
        Archives.Ordinary(zip);Archives.Ordinary(manifest);
        if(new FileInfo(manifest).Length>4194304)throw new InvalidDataException("Manifesto grande demais.");
        var info=JsonSerializer.Deserialize<CopyManifest>(File.ReadAllBytes(manifest))??throw new InvalidDataException();
        if(Archives.Sha(zip)!=info.Sha256 || !info.Files.ContainsKey(info.Original))throw new InvalidDataException("Cópia divergente.");
        using var z=ZipFile.OpenRead(zip);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(var e in z.Entries)
        {
            Archives.Inside(folder,e.FullName);
            if(!seen.Add(e.FullName) || e.Length>Archives.MaxFile || (total+=e.Length)>Archives.MaxBytes ||
               !info.Files.TryGetValue(e.FullName,out string? hash))throw new InvalidDataException("Entrada inesperada.");
            using var s=e.Open();
            if(Convert.ToHexStringLower(SHA256.HashData(s))!=hash)throw new InvalidDataException("Arquivo divergente.");
        }
        if(seen.Count!=info.Files.Count)throw new InvalidDataException("Cópia incompleta.");
        return info;
    }
}
