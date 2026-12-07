using Core;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using static ScannerCases;

static class RecoveryCases
{
    public static void Run(string root)
    {
        Check(!Storage.MeetsSqliteMinimum(new Version(3,50,1)) && Storage.MeetsSqliteMinimum(new Version(3,50,2)),"mínimo SQLite");
        Console.WriteLine("SQLite em execução · "+Storage.SqliteVersion());
        var project=Directory.CreateDirectory(Path.Combine(root,"layout")).FullName;
        var native=Directory.CreateDirectory(Path.Combine(project,"dist")).FullName;
        var managed=Directory.CreateDirectory(Path.Combine(project,"dist-managed")).FullName;
        File.WriteAllText(Path.Combine(project,"Atualizador.sln"),"");
        File.WriteAllText(Path.Combine(managed,"portable.flag"),"");
        Check(Storage.ResolveUserRoot(native,root)==Path.Combine(managed,"Dados"),"inventário compartilhado do projeto");
        Check(Storage.ResolveUserRoot(Path.Combine(project,"Atualizador"),root)==Path.Combine(root,"Atualizador"),"instalação mantém dados por usuário");
        File.WriteAllText(Path.Combine(native,"portable.flag"),"");
        Check(Storage.ResolveUserRoot(native,root)==Path.Combine(native,"Dados"),"pasta portátil explícita");
        var backup=Guid.NewGuid();
        string folder=Path.Combine(root,"recovery");
        using(var first=Storage.Open(Database.Operations,folder))
        {
            Journal.Draft(first,"install","install","owner","plan",Guid.NewGuid());
            Journal.Note(first,"install","RestoreBeginIntent",new{});
            Reject<InvalidOperationException>(()=>Journal.RequireClosedPoints(first));
            Journal.Note(first,"install","RestoreEndReceipt",new{code=1});
            Reject<InvalidOperationException>(()=>Journal.RequireClosedPoints(first));
            Journal.Note(first,"install","RestoreEndReceipt",new{code=0});
            Journal.RequireClosedPoints(first);
        }
        using var db=Storage.Open(Database.Operations,folder);
        object? Sql(string sql)
        {
            using var cmd=db.CreateCommand();cmd.CommandText=sql;return cmd.ExecuteScalar();
        }
        long Prepare(string id,string? restored)
        {
            if(id!="install")Journal.Draft(db,id,id,"owner","plan",Guid.NewGuid());
            string[] states=["Draft","Approved","BaselineSaved","Downloading","BytesVerified","Extracted",
                "TrustVerified","ReadyToMutate","Mutating","Staged","Verifying"];
            for(int i=1;i<states.Length;i++)
            {
                var detail=JsonSerializer.SerializeToElement(new{boot=100L,restoreBackup=restored});
                Journal.Advance(db,id,i-1,states[i-1],states[i],detail,"owner");
            }
            return states.Length-1;
        }
        Sql($"INSERT INTO backup VALUES('{backup:N}','install','old','manifest','verified','now',NULL)");
        Sql($"INSERT INTO operation_item VALUES('install','1','device','target','new','{{}}','{backup:N}','Draft',NULL)");
        long rev=Prepare("install",null);
        var proof=JsonSerializer.SerializeToElement(new{ok=true});
        Journal.Advance(db,"install",rev++,"Verifying","RebootPending",proof,observed:"{}");
        Check(!Journal.CanVerifyAfterRestart(db,"install",100) && !Journal.CanVerifyAfterRestart(db,"install",null)
            && !Journal.CanVerifyAfterRestart(db,"install",99) && Journal.CanVerifyAfterRestart(db,"install",101)
            && !Journal.CanVerifyAfterRestart(db,"missing",101),"comprovação de reinício");
        Reject<InvalidOperationException>(()=>Journal.RequireAvailable(db,backup));
        Journal.Advance(db,"install",rev++,"RebootPending","Verifying",proof);
        Journal.Advance(db,"install",rev,"Verifying","RollbackPending",proof,observed:"{}");
        Reject<InvalidOperationException>(()=>Journal.RequireAvailable(db,null));
        Reject<InvalidOperationException>(()=>Journal.RequireAvailable(db,Guid.NewGuid()));
        Journal.RequireAvailable(db,backup);
        long restoreRev=Prepare("restore",backup.ToString("N"));
        Sql("INSERT INTO operation_item VALUES('restore','1','device','restore','old','{}',NULL,'Verifying',NULL)");
        Sql("CREATE TRIGGER stop BEFORE INSERT ON journal WHEN NEW.phase='RolledBack' BEGIN SELECT RAISE(ABORT,'power'); END");
        void Finish()=>Journal.Advance(db,"restore",restoreRev,"Verifying","Succeeded",proof,observed:"{}");
        Reject<SqliteException>(Finish);
        Check((long)Sql("SELECT count(*) FROM operation WHERE state IN ('RollbackPending','Verifying')")! ==2 &&
            Sql("SELECT observed_json FROM operation_item WHERE operation_id='restore'") is DBNull,"rollback atômico de duas operações");
        Sql("DROP TRIGGER stop");
        Finish();
        Journal.RequireAvailable(db,null);
        Check((string?)Sql("SELECT state FROM operation WHERE id='install'")=="RolledBack" &&
            (string?)Sql("SELECT state FROM operation_item WHERE operation_id='install'")=="RolledBack","restauração dirigida");
        Console.WriteLine("Recuperação, reinício e falha transacional OK (simulados)");
    }
}
