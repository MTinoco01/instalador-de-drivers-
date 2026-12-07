using System.Diagnostics.Eventing.Reader;

namespace Core;

internal static class BootEvidence
{
    static long Latest(string filter)
    {
        var query=new EventLogQuery("System",PathType.LogName,filter){ReverseDirection=true};
        using var reader=new EventLogReader(query);
        using var entry=reader.ReadEvent();
        return entry?.RecordId is long id && id>0?id:
            throw new InvalidOperationException("Registro necessário ausente no log Sistema.");
    }
    public static long LastStart()=>Latest("*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]");
    public static long BeforeMutation()
    {
        _=LastStart();
        return Latest("*");
    }
}
