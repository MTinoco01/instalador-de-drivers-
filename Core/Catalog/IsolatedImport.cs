using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Core;

public static class IsolatedImport
{
    [DllImport("NativeBridge.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory|DllImportSearchPath.System32)]
    static extern int IsolatedExtractEx(string exe,string dir,string profile,bool cab,string runtime,out int stage);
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
            // Only these runtime files are readable by the unique AppContainer. No ACL changes to the installation.
            var runtime=Directory.CreateDirectory(Path.Combine(dir,"bin")).FullName;
            Archives.Ordinary(runtime);
            foreach(var file in new[]{"Extractor.exe","Extractor.dll","Extractor.deps.json","Extractor.runtimeconfig.json","Core.dll"}){
                var original=Path.Combine(AppContext.BaseDirectory,file);
                Archives.Ordinary(original);
                File.Copy(original,Path.Combine(runtime,file));
            }
            int error=IsolatedExtractEx(Path.Combine(runtime,"Extractor.exe"),dir,"Atualizador."+id,ext==".cab",runtime,out var stage);
            if(error!=0){
                string step=stage switch{
                    1=>"criar perfil",2=>"criar pasta de baixa integridade",3 or 13=>"preparar executável",
                    4=>"definir limites",5=>"iniciar extrator",6=>"associar processo",7=>"ler pacote",
                    8 or 18=>"preparar pacote",9=>"recolher arquivos",_=>"preparar ambiente"};
                throw new Win32Exception(error,$"Extração isolada | {step} | código {error}. {new Win32Exception(error).Message}");
            }
            string expanded=Path.Combine(dir,"expanded");
            Archives.Ordinary(expanded);
            return Ingest.Folder(expanded,origin+"#sha256="+digest);
        }
        finally {Directory.Delete(dir,true);}
    }
    public static async Task<ImportReport[]> CatalogUpdate(Guid id,CancellationToken ct,IProgress<string>? progress=null,IProgress<TransferProgress>? transfer=null)
    {
        var reports=new List<ImportReport>();
        foreach(var url in await MicrosoftCatalog.Links(id,ct)){
            progress?.Report("Baixando pacote");
            var path=await Download.FileAsync(url,null,ct,transfer);
            progress?.Report("Extraindo pacote");
            reports.Add(Archive(path,url));
        }
        return reports.ToArray();
    }
    public static ImportReport[] Wua(Offer selected,IProgress<string>? progress=null,IProgress<TransferProgress>? transfer=null)
    {
        progress?.Report("Consultando o Windows Update");
        string dir=WindowsUpdates.Fetch(selected,transfer,progress),origin="wua:"+selected.Id+"/"+selected.Revision;
        progress?.Report("Validando arquivos");
        var files=Archives.Files(dir);
        var cabs=files.Where(p=>p.EndsWith(".cab",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(cabs.Length>0 && !File.Exists(Path.Combine(AppContext.BaseDirectory,"NativeBridge.dll"))) throw new InvalidOperationException("O WUA baixou um CAB que exige extração isolada na versão nativa.");
        return cabs.Length>0?cabs.Select(p=>Archive(p,origin)).ToArray():[Ingest.Folder(dir,origin)];
    }
}

