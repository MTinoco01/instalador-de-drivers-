using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Core;

public static class IsolatedImport
{
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory|DllImportSearchPath.System32)]
    static extern int IsolatedExtract(string exe,string dir,string profile,bool cab);
    public static ImportReport Archive(string source,string origin)
    {
        string ext=Path.GetExtension(source).ToLowerInvariant();
        if(ext is not (".zip" or ".cab") || new FileInfo(source).Length>Archives.MaxBytes) throw new InvalidDataException();
        string id=Guid.NewGuid().ToString("N"),dir=Path.Combine(Storage.UserRoot,"Sandbox",id);
        Directory.CreateDirectory(dir);Archives.Ordinary(dir);
        try
        {
            string copy=Path.Combine(dir,"source"+ext);
            File.Copy(source,copy);
            string digest=Archives.Sha(copy);
            int error=IsolatedExtract(Path.Combine(AppContext.BaseDirectory,"Extractor.exe"),dir,"Atualizador."+id,ext==".cab");
            if(error!=0) throw new Win32Exception(error,"Extração isolada indisponível ou pacote rejeitado. Código "+error);
            string expanded=Path.Combine(dir,"expanded");
            Archives.Ordinary(expanded);
            return Ingest.Folder(expanded,origin+"#sha256="+digest);
        }
        finally {Directory.Delete(dir,true);}
    }
    public static async Task<ImportReport[]> CatalogUpdate(Guid id,CancellationToken ct)
    {
        var reports=new List<ImportReport>();
        foreach(var url in await MicrosoftCatalog.Links(id,ct))
            reports.Add(Archive(await Download.FileAsync(url,null,ct),url));
        return reports.ToArray();
    }
    public static ImportReport[] Wua(Offer selected)
    {
        string dir=WindowsUpdates.Fetch(selected),origin="wua:"+selected.Id+"/"+selected.Revision;
        var files=Archives.Files(dir);
        var cabs=files.Where(p=>p.EndsWith(".cab",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(cabs.Length>0 && !File.Exists(Path.Combine(AppContext.BaseDirectory,"NativeBridge.dll"))) throw new InvalidOperationException("O WUA baixou um CAB que exige extração isolada na versão nativa.");
        return cabs.Length>0?cabs.Select(p=>Archive(p,origin)).ToArray():[Ingest.Folder(dir,origin)];
    }
}

