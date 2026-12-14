using Core;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using static ScannerCases;

if(args is ["--pipe-client",var nonce,var parent]){await PipeCases.Client(nonce,uint.Parse(parent));return;}
if(args is ["--wal-writer",var token]){CrashCases.Writer(Guid.ParseExact(token,"N"));return;}
int api=Array.IndexOf(args,"--catalog-dir");
string? catalogDir=api<0?null:Path.GetFullPath(args[api+1]);
if(args.Contains("--require-current-sqlite"))
{
    var actual=Storage.SqliteVersion();
    if(actual<new Version(3,54,1) || !Storage.MeetsSqliteMinimum(actual))
    {
        Console.Error.WriteLine($"SQLite carregado {actual}. Esta publicação exige 3.54.1 ou superior.");
        Environment.ExitCode=2;
        return;
    }
    Console.WriteLine($"SQLite carregado e validado · {actual}");
}
try
{
    PipeCases.Run().GetAwaiter().GetResult();
    GamingCases.Run();
    VendorCases.Run().GetAwaiter().GetResult();
    WindowsCases.Run(); ScannerCases.Run(); UpdateCases.Run(); CatalogLookupCases.Run();
    BatchCases.Run().GetAwaiter().GetResult(); CrashCases.Run(); Suite.Run(catalogDir);
}
catch(Exception ex)
{
    Console.Error.WriteLine(ex);
    Environment.ExitCode=1;
    return;
}
string root=Directory.CreateTempSubdirectory("Atualizador-").FullName;
try
{
    DownloadCases.Run(root).GetAwaiter().GetResult();
    IsolationCases.Run(root);
    RecoveryCases.Run(root);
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
    if(!args.Contains("--managed")) NativeCases.Run(root);
    using var monitor=DeviceWatch.Open();
    var unsigned=Path.Combine(root,"unsigned.exe");
    File.WriteAllText(unsigned,"unsigned");
    Reject<System.Security.Cryptography.CryptographicException>(()=>NativeTrust.FileSignature(unsigned));
    var scan=Scanner.Scan(default,monitor.Revision);
    Check(scan.Devices.Length>0,"inventário nativo");
    if(args.Contains("--copy-test"))
    {
        var small=scan.Devices.Select(d=>d.InfPath).OfType<string>().Distinct()
            .Where(n=>n.StartsWith("oem",StringComparison.OrdinalIgnoreCase)).Select(n=>{
                try{var dir=Path.GetDirectoryName(LocalCopies.Locate(n))!;
                    return (Name:n,Size:Archives.Files(dir).Sum(f=>new FileInfo(f).Length));}
                catch{return (Name:n,Size:long.MaxValue);}
            }).OrderBy(x=>x.Size).First();
        Check(small.Size<100_000_000,"pacote pequeno para ensaio");
        string folder=LocalCopies.Export(small.Name,root);
        var copy=LocalCopies.Verify(folder);
        Console.WriteLine($"Cópia OEM real validada · {copy.Files.Count} arquivos");
        using(var stream=File.OpenWrite(Path.Combine(folder,"driver.zip")))stream.WriteByte(0);
        Reject<InvalidDataException>(()=>LocalCopies.Verify(folder));
    }
    using (var cache=Storage.Open(Database.Inventory,root)) Storage.Save(cache,scan);
    using (var cache=Storage.Open(Database.Inventory,root))
        Check(Storage.Latest(cache)?.Generation==scan.Generation,"reabertura");
    Console.WriteLine($"SQLite e journal OK · monitor PnP ativo · {scan.Host.Architecture} · {scan.Devices.Length} instâncias");
}
finally { Directory.Delete(root,true); }
