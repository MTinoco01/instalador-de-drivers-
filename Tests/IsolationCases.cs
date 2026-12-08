using Core;
using Microsoft.Data.Sqlite;
using System.IO.Compression;
using static ScannerCases;

static class IsolationCases
{
    static long Number(SqliteConnection db,string sql,SqliteTransaction? tx=null)
    {
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText=sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public static void Run(string root)
    {
        foreach(var kind in Enum.GetValues<Database>())
        {
            string folder=Path.Combine(root,"isolation",kind.ToString());
            using var reader=Storage.Open(kind,folder);
            using var writer=Storage.Open(kind,folder);
            Number(writer,"CREATE TABLE test_parent(id INTEGER PRIMARY KEY)");
            Number(writer,"CREATE TABLE test_child(id INTEGER REFERENCES test_parent(id))");
            using(var snapshot=reader.BeginTransaction(deferred:true))
            {
                Check(Number(reader,"SELECT count(*) FROM test_parent",snapshot)==0,"snapshot inicial");
                using(var change=writer.BeginTransaction())
                {
                    Number(writer,"INSERT INTO test_parent VALUES(1)",change);
                    Number(writer,"INSERT INTO test_child VALUES(1)",change);
                    change.Commit();
                }
                Check(Number(reader,"SELECT count(*) FROM test_child",snapshot)==0,"leitura WAL estável");
                snapshot.Commit();
            }
            Check(Number(reader,"SELECT count(*) FROM test_child")==1,"commit visível após encerrar snapshot");
            try
            {
                Number(writer,"INSERT INTO test_child VALUES(99)");
                throw new Exception("chave estrangeira inválida aceita");
            }
            catch(SqliteException ex) when(ex.SqliteExtendedErrorCode==787){}
            using(var tx=writer.BeginTransaction())
            {
                Number(writer,"INSERT INTO test_parent VALUES(2)",tx);
                tx.Rollback();
            }
            Check(Number(reader,"SELECT count(*) FROM test_parent")==1,"rollback isolado");
            Check(Number(reader,"SELECT count(*) FROM pragma_foreign_key_check")==0,"integridade referencial");
            Number(writer,"PRAGMA user_version=999");
            Reject<InvalidDataException>(()=>Storage.Open(kind,folder).Dispose());
            Check(Number(reader,"PRAGMA user_version")==999,"versão futura preservada");
        }
        Console.WriteLine("SQLite OK nos três bancos: snapshot WAL, commit, rollback, FK e esquema futuro");

        void RejectZip(string id,Action<ZipArchive> create)
        {
            string path=Path.Combine(root,id+".zip");
            using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))create(zip);
            Reject<InvalidDataException>(()=>Archives.Extract(path,Path.Combine(root,id)));
        }
        RejectZip("case",z=>{z.CreateEntry("a.inf");z.CreateEntry("A.INF");});
        RejectZip("alias",z=>{z.CreateEntry("a/b.inf");z.CreateEntry(@"a\b.inf");});
        RejectZip("link",z=>z.CreateEntry("link").ExternalAttributes=unchecked((int)0xa1ff0000));
        RejectZip("reparse",z=>z.CreateEntry("junction").ExternalAttributes=1024);
        RejectZip("directory",z=>{using var stream=z.CreateEntry("folder/").Open();stream.WriteByte(1);});
        RejectZip("deep",z=>z.CreateEntry(string.Join("/",Enumerable.Repeat("a",21))));
        RejectZip("many",z=>{for(int i=0;i<4097;i++)z.CreateEntry(i+".txt");});
        string occupied=Directory.CreateDirectory(Path.Combine(root,"occupied")).FullName;
        string sentinel=Path.Combine(occupied,"a.inf");
        File.WriteAllText(sentinel,"original");
        Reject<InvalidDataException>(()=>Archives.Extract(Path.Combine(root,"case.zip"),occupied));
        Check(File.ReadAllText(sentinel)=="original","destino ocupado preservado");
        Console.WriteLine("ZIP OK: duplicatas, links, limites, diretórios e destino ocupado");
    }
}
