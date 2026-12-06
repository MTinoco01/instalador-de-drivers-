using System.Text.Json;

namespace Core;

public static class ScanLog
{
    // Somente agregados. O inventário detalhado fica no banco do usuário.
    public static void Write(Snapshot s)
    {
        string dir=Path.Combine(Storage.UserRoot,"Logs");
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"scan.jsonl");
        if (File.Exists(path) && new FileInfo(path).Length>=1024*1024)
            File.Move(path,path+".1",true);
        var entry=new { schema=1,s.Generation,s.FinishedUtc,s.Host.Architecture,
            durationMs=(s.FinishedUtc-s.StartedUtc).TotalMilliseconds,s.ErrorCount,
            counts=s.Devices.GroupBy(d=>d.Presence).ToDictionary(g=>g.Key.ToString(),g=>g.Count()) };
        File.AppendAllText(path,JsonSerializer.Serialize(entry)+Environment.NewLine);
    }
}
