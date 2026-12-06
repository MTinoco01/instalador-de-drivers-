using Core;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using static ScannerCases;

ScannerCases.Run(); Suite.Run();
string root=Directory.CreateTempSubdirectory("Atualizador-").FullName;
try
{
    foreach (var kind in Enum.GetValues<Database>())
    {
        using var db=Storage.Open(kind,root);
        using var q=db.CreateCommand();
        object? Scalar(string sql) { q.CommandText=sql; return q.ExecuteScalar(); }
        Check((string?)Scalar("PRAGMA journal_mode")=="wal" && (long)Scalar("PRAGMA foreign_keys")! == 1 &&
              (long)Scalar("PRAGMA synchronous")! == 2,"PRAGMAs");
        Check((string?)Scalar("PRAGMA integrity_check")=="ok","integridade");
        if (kind!=Database.Operations) continue;
        Journal.Draft(db,"op","key","owner","hash",Guid.NewGuid());
        Reject<SqliteException>(()=>Journal.Draft(db,"op2","key","owner","hash",Guid.NewGuid()));
        var detail=JsonSerializer.SerializeToElement(new { test=true });
        Reject<InvalidOperationException>(()=>Journal.Advance(db,"op",0,"Draft","Mutating",detail));
        Reject<InvalidOperationException>(()=>Journal.Advance(db,"op",0,"Draft","Approved",detail));
        Scalar("CREATE TRIGGER fail BEFORE INSERT ON journal BEGIN SELECT RAISE(ABORT,'test'); END");
        Reject<SqliteException>(()=>Journal.Advance(db,"op",0,"Draft","Approved",detail,"admin"));
        Check((long)Scalar("SELECT revision FROM operation")! == 0,"rollback atômico");
        Scalar("DROP TRIGGER fail");
        Journal.Advance(db,"op",0,"Draft","Approved",detail,"admin");
        Reject<InvalidOperationException>(()=>Journal.Advance(db,"op",0,"Draft","Approved",detail,"admin"));
        Check((long)Scalar("SELECT count(*) FROM journal")! == 2,"journal");
        Check(!Journal.Allowed("InterruptedUnknown","Mutating"),"sem repetição cega");
    }
    using var monitor=DeviceWatch.Open();
    var scan=Scanner.Scan(default,monitor.Revision);
    Check(scan.Devices.Length>0,"inventário nativo");
    using (var cache=Storage.Open(Database.Inventory,root)) Storage.Save(cache,scan);
    using (var cache=Storage.Open(Database.Inventory,root))
        Check(Storage.Latest(cache)?.Generation==scan.Generation,"reabertura");
    Console.WriteLine($"SQLite, journal e monitor OK · {scan.Host.Architecture} · {scan.Devices.Length} instâncias");
}
finally { Directory.Delete(root,true); }

