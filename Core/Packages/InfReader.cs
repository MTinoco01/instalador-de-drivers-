using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Core;

// SetupAPI resolve Strings e campos entre aspas. Nenhuma seção de instalação é executada.
internal sealed class InfReader : SafeHandleMinusOneIsInvalid
{
    [StructLayout(LayoutKind.Sequential)]
    struct Context { public nint Inf,CurrentInf; public uint Section,Line; }
    const string Dll="setupapi.dll";
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern nint SetupOpenInfFileW(string file,string? cls,uint style,out uint line);
    [DllImport(Dll)] static extern void SetupCloseInfFile(nint inf);
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool SetupFindFirstLineW(InfReader inf,string section,string? key,out Context c);
    [DllImport(Dll)] static extern bool SetupFindNextLine(ref Context c,out Context next);
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool SetupFindNextMatchLineW(ref Context c,string key,out Context next);
    [DllImport(Dll)] static extern uint SetupGetFieldCount(ref Context c);
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern bool SetupGetStringFieldW(ref Context c,uint index,StringBuilder text,uint cap,out uint needed);
    protected override bool ReleaseHandle(){SetupCloseInfFile(handle);return true;}
    InfReader(string path):base(true)
    {
        SetHandle(SetupOpenInfFileW(path,null,2,out var line));
        if(IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError(),$"INF inválido na linha {line}.");
    }
    IEnumerable<string[]> Lines(string section,string? key=null)
    {
        if(!SetupFindFirstLineW(this,section,key,out var c)) yield break;
        for(int i=0;;i++)
        {
            uint n=SetupGetFieldCount(ref c);
            if(i>=20000 || n>512) throw new InvalidDataException("INF excede os limites.");
            var row=new string[n];
            for(uint j=0;j<n;j++)
            {
                var text=new StringBuilder(4096);
                if(!SetupGetStringFieldW(ref c,j+1,text,4096,out _)) throw new Win32Exception(Marshal.GetLastPInvokeError());
                row[j]=text.ToString().Trim();
            }
            yield return row;
            Context next;
            if(!(key==null?SetupFindNextLine(ref c,out next):SetupFindNextMatchLineW(ref c,key,out next))) yield break;
            c=next;
        }
    }
    string? Field(string key)=>Lines("Version",key).SingleOrDefault()?.FirstOrDefault();
    static int? Number(string? s)=>string.IsNullOrEmpty(s)?null:s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?
        Convert.ToInt32(s[2..],16):int.Parse(s,NumberStyles.None,CultureInfo.InvariantCulture);
    public static Target[] Parse(string root,string file,string hash,long bytes)
    {
        if(new FileInfo(file).Length>16*1024*1024) throw new InvalidDataException("INF grande demais.");
        using var inf=new InfReader(file);
        string rel=Path.GetRelativePath(root,file).Replace('\\','/');
        var version=inf.Lines("Version","DriverVer").SingleOrDefault();
        if(version is not [_,_] || !Guid.TryParse(inf.Field("ClassGuid"),out var cls) ||
            !DateOnly.TryParseExact(version[0],"M/d/yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date) ||
            !Version.TryParse(version[1],out var v) || new[]{v.Major,v.Minor,v.Build,v.Revision}.Any(n=>n is <0 or >65535))
            throw new InvalidDataException($"DriverVer ou ClassGuid inválido em {rel}.");
        string provider=inf.Field("Provider")??throw new InvalidDataException("Provider ausente.");
        string role=inf.Field("Class")?.ToUpperInvariant() switch {"EXTENSION"=>"extension","SOFTWARECOMPONENT"=>"software_component",_=>"base"};
        string risk=Policy.Risk(cls);
        string release=Matching.Digest(hash+"|"+rel);
        var targets=new List<Target>();
        foreach(var manufacturer in inf.Lines("Manufacturer"))
        foreach(string decoration in manufacturer.Skip(1))
        {
            string[] a=decoration.ToLowerInvariant().Split('.');
            string arch=a[0] switch {"ntamd64"=>"x64","ntarm64"=>"arm64",_=>""};
            if(arch=="" || a.Length>6) continue;
            int major=Number(a.ElementAtOrDefault(1))??10,minor=Number(a.ElementAtOrDefault(2))??0;
            int? product=Number(a.ElementAtOrDefault(3)),suite=Number(a.ElementAtOrDefault(4));
            int build=Number(a.ElementAtOrDefault(5))??0;
            string models=manufacturer[0]+"."+decoration;
            string cat=inf.Field("CatalogFile."+a[0])??inf.Field("CatalogFile.NT")??inf.Field("CatalogFile")??"";
            if(!cat.EndsWith(".cat",StringComparison.OrdinalIgnoreCase)) continue;
            string path=Archives.Inside(Path.GetDirectoryName(file)!,cat);
            if(!File.Exists(path)) continue;
            string catalog=Path.GetRelativePath(root,path).Replace('\\','/');
            int index=0;
            foreach(var row in inf.Lines(models))
            {
                if(row.Length<2 || row[0].Length==0 || row.Skip(1).Any(x=>!Matching.ValidId(x))) continue;
                var ids=row.Skip(1).Select((x,i)=>new ModelId(x.ToUpperInvariant(),i==0?"hardware":"compatible",i)).ToArray();
                string id=Matching.Digest(release+"|"+models+"|"+(index++)+"|"+row[0]);
                targets.Add(new(id,release,hash,rel,catalog,models,row[0],provider,cls,arch,major,minor,build,null,
                    date,v,ids,role,product,suite,Risk:risk,Bytes:bytes));
            }
        }
        return targets.ToArray();
    }
}
public static class Policy
{
    // Somente periféricos de baixo impacto entram no fluxo de vínculo individual.
    public static string Risk(Guid cls)=>cls.ToString("D") switch {
        "4d36e96f-e325-11ce-bfc1-08002be10318" or "4d36e96b-e325-11ce-bfc1-08002be10318" or
        "4d36e972-e325-11ce-bfc1-08002be10318" or "4d36e968-e325-11ce-bfc1-08002be10318" or
        "4d36e96c-e325-11ce-bfc1-08002be10318"=>"sensitive",
        "6bdd1fc6-810f-11d0-bec7-08002be2092f" or "ca3e7ab9-b4c3-4ae6-8251-579ef933890f" or
        "4d36e96e-e325-11ce-bfc1-08002be10318" or "4d36e979-e325-11ce-bfc1-08002be10318"=>"normal",
        _=>"critical"
    };
}
public record ImportReport(int Targets,string Hash,string[] Warnings);
public static class Ingest
{
    public static ImportReport Folder(string source,string origin="offline",string? root=null)
    {
        root??=Storage.UserRoot;
        string work=Path.Combine(root,"Incoming",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string zip=Path.Combine(work,"source.zip"),tree=Path.Combine(work,"files");
            long expanded=Archives.Pack(Path.GetFullPath(source),zip);
            string hash=Archives.Sha(zip);
            Archives.Extract(zip,tree);
            var targets=new List<Target>();var errors=new List<string>();
            foreach(string file in Archives.Files(tree).Where(p=>p.EndsWith(".inf",StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var rows=InfReader.Parse(tree,file,hash,new FileInfo(zip).Length);
                    if(rows.Length==0) errors.Add(Path.GetFileName(file)+" sem modelo x64/ARM64 explícito e CAT disponível");
                    targets.AddRange(rows);
                }
                catch(Exception e) when(e is InvalidDataException or Win32Exception or FormatException or InvalidOperationException or OverflowException)
                {errors.Add(Path.GetFileName(file)+" · "+e.Message);}
            }
            if(targets.Count==0) throw new InvalidDataException("Nenhum alvo importável. "+string.Join(" ",errors.Take(4)));
            string blob=Catalog.Blob(hash,root);
            Directory.CreateDirectory(Path.GetDirectoryName(blob)!);
            if(!File.Exists(blob)) File.Move(zip,blob);
            if(Archives.Sha(blob)!=hash) throw new InvalidDataException("Cache divergente.");
            Catalog.Store(root,targets.ToArray(),expanded,origin);
            return new(targets.Count,hash,errors.ToArray());
        }
        finally {Directory.Delete(work,true);}
    }
}

