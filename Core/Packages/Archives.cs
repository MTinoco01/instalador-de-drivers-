using System.ComponentModel;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Core;

public static class Archives
{
    public const long MaxBytes=2L*1024*1024*1024, MaxFile=1024L*1024*1024;
    const int MaxEntries=4096;
    public static string Sha(string path)
    {
        using var input=File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(input));
    }
    public static void Ordinary(string path)
    {
        for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Redirecionamento bloqueado.");
    }
    public static string Inside(string root,string relative)
    {
        var parts=relative.Replace('\\','/').Split('/');
        if(parts.Length>20 || relative.Length>225 || parts.Any(p=>p.Length==0 || p.EndsWith('.') || p.EndsWith(' ') ||
            p.Any(c=>c<' ' || "<>:\"|?*".Contains(c)) ||
            Regex.IsMatch(p.Split('.')[0].TrimEnd(),@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)))
            throw new InvalidDataException("Nome inseguro no pacote.");
        string full=Path.GetFullPath(Path.Combine(root,Path.Combine(parts)));
        if(!Path.GetRelativePath(root,full).Replace('\\','/').Equals(string.Join('/',parts),StringComparison.Ordinal))
            throw new InvalidDataException("Caminho ambíguo.");
        return full;
    }
    public static string[] Files(string root)
    {
        Ordinary(root);
        var files=new List<string>();
        var dirs=new Stack<string>();dirs.Push(root);
        int count=0;
        while(dirs.TryPop(out var dir))
        foreach(string path in Directory.EnumerateFileSystemEntries(dir))
        {
            if(++count>MaxEntries) throw new InvalidDataException("Itens demais.");
            Ordinary(path);
            Inside(root,Path.GetRelativePath(root,path));
            if(Directory.Exists(path)) dirs.Push(path); else files.Add(path);
        }
        return files.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    sealed class Budget
    {
        readonly HashSet<string> names=new(StringComparer.OrdinalIgnoreCase);
        long total;
        public string Reserve(string root,string name,long size)
        {
            var path=Inside(root,name);
            if(!names.Add(path) || names.Count>MaxEntries || size<0 || size>MaxFile || (total+=size)>MaxBytes)
                throw new InvalidDataException("Duplicata ou limite de extração excedido.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Ordinary(Path.GetDirectoryName(path)!);
            return path;
        }
    }
    static void Copy(Stream input,Stream output,long expected)
    {
        byte[] b=new byte[81920];long n=0;
        for(int read;(read=input.Read(b))!=0;)
        {
            if((n+=read)>expected) throw new InvalidDataException("Tamanho excedido.");
            output.Write(b,0,read);
        }
        if(n!=expected) throw new InvalidDataException("Arquivo truncado.");
    }
    public static long Pack(string root,string output)
    {
        var files=Files(root);
        using var dest=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var zip=new ZipArchive(dest,ZipArchiveMode.Create);
        long total=0;
        foreach(var file in files)
        {
            using var input=File.OpenRead(file);
            if(input.Length>MaxFile || (total+=input.Length)>MaxBytes) throw new InvalidDataException("Pasta grande demais.");
            var entry=zip.CreateEntry(Path.GetRelativePath(root,file).Replace('\\','/'),CompressionLevel.NoCompression);
            entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
            using var stream=entry.Open();
            Copy(input,stream,input.Length);
        }
        return total;
    }
    public static void Extract(string file,string root)
    {
        Ordinary(file);
        if(new FileInfo(file).Length>MaxBytes || Directory.Exists(root)) throw new InvalidDataException("Destino ocupado ou pacote grande demais.");
        Directory.CreateDirectory(root); Ordinary(root);
        var limits=new Budget();
        if(Path.GetExtension(file).Equals(".cab",StringComparison.OrdinalIgnoreCase)){Cab(file,root,limits);return;}
        using var zip=ZipFile.OpenRead(file);
        if(zip.Entries.Count>MaxEntries) throw new InvalidDataException("Itens demais.");
        foreach(var e in zip.Entries)
        {
            int kind=(e.ExternalAttributes>>16)&0xf000;
            if(kind is not (0 or 0x4000 or 0x8000) || (e.ExternalAttributes&1024)!=0 ||
                e.Length>Math.Max(1048576L,e.CompressedLength*200)) throw new InvalidDataException("Entrada ou compressão proibida.");
            bool dir=e.FullName.EndsWith('/') || e.FullName.EndsWith('\\');
            string path=limits.Reserve(root,dir?e.FullName[..^1]:e.FullName,e.Length);
            if(dir){if(e.Length!=0) throw new InvalidDataException(); Directory.CreateDirectory(path);continue;}
            using var input=e.Open();
            using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            Copy(input,output,e.Length);
        }
    }
    delegate uint Callback(nint context,uint message,nuint p1,nuint p2);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool SetupIterateCabinetW(string file,uint reserved,Callback callback,nint context);
    static void Cab(string file,string root,Budget budget)
    {
        Exception? failure=null;
        var expected=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        uint Notify(nint _,uint msg,nuint a,nuint b)
        {
            try
            {
                if(failure!=null) return msg==0x11?0u:13u;
                if(msg==0x12) throw new InvalidDataException("CAB multipartes bloqueado.");
                if(msg==0x13 && Marshal.ReadInt32((nint)a,2*IntPtr.Size)!=0) throw new InvalidDataException("Falha na extração CAB.");
                if(msg!=0x11) return 0;
                var p=(nint)a;
                string name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(p))??throw new InvalidDataException();
                long size=unchecked((uint)Marshal.ReadInt32(p,IntPtr.Size));
                string path=budget.Reserve(root,name,size);
                if(path.Length>=260 || File.Exists(path)) throw new InvalidDataException("Destino CAB inválido.");
                expected.Add(path,size);
                var chars=(path+'\0').ToCharArray();
                Marshal.Copy(chars,0,p+IntPtr.Size+14,chars.Length);
                return 1; // FILEOP_DOIT
            }
            catch(Exception ex){failure=ex;return msg==0x11?0u:13u;}
        }
        bool ok=SetupIterateCabinetW(Path.GetFullPath(file),0,Notify,0);
        int error=Marshal.GetLastPInvokeError();
        if(failure!=null) throw new InvalidDataException("CAB rejeitado.",failure);
        if(!ok) throw new Win32Exception(error);
        if(expected.Count==0 || Files(root).Length!=expected.Count || expected.Any(x=>new FileInfo(x.Key).Length!=x.Value))
            throw new InvalidDataException("Conteúdo CAB divergente.");
    }
}
