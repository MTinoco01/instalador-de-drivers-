using Core;
using System.Diagnostics;
using System.Text.Json;
using static ScannerCases;

internal static class CrashCases
{
    // Only the child owns this database. The parent terminates it while a write is open.
    public static void Writer(Guid token)
    {
        var dir=Path.Combine(Path.GetTempPath(),"Atualizador-WAL-"+token.ToString("N"));
        if(Directory.Exists(dir))throw new IOException("Pasta de teste já existe.");
        using var db=Storage.Open(Database.Operations,dir);
        Journal.Draft(db,"test","key","owner","hash",Guid.NewGuid());
        Journal.Advance(db,"test",0,"Draft","Approved",JsonSerializer.SerializeToElement(new{}),"owner");
        using var tx=db.BeginTransaction();
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="UPDATE operation SET state='BaselineSaved',revision=2 WHERE id='test'";
        Check(cmd.ExecuteNonQuery()==1,"escrita pendente");
        cmd.CommandText="INSERT INTO journal(operation_id,seq,phase,timestamp_utc,detail_json) VALUES('test',3,'BaselineSaved','test',hex(zeroblob(2000000)))";
        cmd.ExecuteNonQuery();
        Console.WriteLine("READY");Console.Out.Flush();
        Thread.Sleep(TimeSpan.FromSeconds(45));
    }

    public static void Run()
    {
        var token=Guid.NewGuid();
        var dir=Path.Combine(Path.GetTempPath(),"Atualizador-WAL-"+token.ToString("N"));
        var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        if(Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(CrashCases).Assembly.Location);
        info.ArgumentList.Add("--wal-writer");info.ArgumentList.Add(token.ToString("N"));
        using var child=Process.Start(info)!;
        try
        {
            Check(child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult()=="READY","processo gravador");
            child.Kill();child.WaitForExit();
            Check(File.Exists(Path.Combine(dir,"operations.db-wal")),"WAL após interrupção");
            using var db=Storage.Open(Database.Operations,dir);
            object? Read(string sql){using var cmd=db.CreateCommand();cmd.CommandText=sql;return cmd.ExecuteScalar();}
            Check((string?)Read("PRAGMA integrity_check")=="ok" && Read("PRAGMA foreign_key_check")==null,"integridade após interrupção");
            Check((long)Read("SELECT count(*) FROM operation WHERE state='Approved' AND revision=1")! ==1,"último estado confirmado");
            Check((long)Read("SELECT count(*) FROM journal")! ==2 && (string?)Read("SELECT phase FROM journal ORDER BY seq DESC LIMIT 1")=="Approved","evento parcial descartado");
            Reject<InvalidOperationException>(()=>Journal.RequireAvailable(db,null));
            Journal.Advance(db,"test",1,"Approved","FailedSafe",JsonSerializer.SerializeToElement(new{}));
            Journal.RequireAvailable(db,null);
            Console.WriteLine("WAL após interrupção real do processo de teste OK");
        }
        finally
        {
            if(!child.HasExited){child.Kill();child.WaitForExit();}
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }
}
