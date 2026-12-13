using System.Text.Json;

namespace Core;

// Só guarda metadados de descoberta. A elegibilidade vem da leitura do INF.
public static class DiscoveryCache
{
    const int MaxBytes=1024*1024;
    static string FileName(string root,string id)=>Path.Combine(root,"ConsultasMicrosoft",Matching.Digest(id.ToUpperInvariant())+".json");

    public static bool Fresh(CatalogPage? page,string id,DateTimeOffset now)=>
        page is {Error:null,Packages:{Length:<=500}} &&
        string.Equals(page.Hardware,id,StringComparison.OrdinalIgnoreCase) &&
        page.CheckedUtc<=now && page.CheckedUtc>now.AddHours(-24) &&
        page.Packages.All(p=>p!=null && p.Id!=Guid.Empty && !string.IsNullOrWhiteSpace(p.Title) && p.Title.Length<=4096);

    public static CatalogPage? Read(string root,string id,DateTimeOffset now)
    {
        try
        {
            string path=FileName(root,id);
            if(!File.Exists(path))return null;
            Archives.Ordinary(path);
            using var stream=File.OpenRead(path);
            if(stream.Length>MaxBytes)return null;
            var page=JsonSerializer.Deserialize<CatalogPage>(stream);
            return Fresh(page,id,now)?page:null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){return null;}
    }

    public static bool Save(string root,CatalogPage page,DateTimeOffset now)
    {
        if(!Fresh(page,page.Hardware,now))return false;
        try
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(page);
            if(bytes.Length>MaxBytes)return false;
            string path=FileName(root,page.Hardware);
            string folder=Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder);
            Archives.Ordinary(folder);
            Manifests.Atomic(path,bytes);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){return false;}
    }
}
