using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core;

public enum Database { Catalog = 0x41544341, Operations = 0x41544f50, Inventory = 0x4154494e }

public static class Storage
{
    public static Version SqliteVersion()
    {
        using var db=new SqliteConnection("Data Source=:memory:;Pooling=False");
        db.Open();
        return Version.Parse(db.ServerVersion);
    }
    public static bool MeetsSqliteMinimum(Version version)=>version>=new Version(3,50,2);

    public static string UserRoot { get; } = ResolveUserRoot(AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    internal static string ResolveUserRoot(string application,string local)
    {
        var app=new DirectoryInfo(application);
        if(File.Exists(Path.Combine(app.FullName,"portable.flag")))return Path.Combine(app.FullName,"Dados");
        // Both project builds use the existing portable inventory. Installed copies keep per-user storage.
        if(app.Name.Equals("dist",StringComparison.OrdinalIgnoreCase) && app.Parent is DirectoryInfo project &&
            File.Exists(Path.Combine(project.FullName,"Atualizador.sln")))
        {
            var managed=Path.Combine(project.FullName,"dist-managed");
            if(File.Exists(Path.Combine(managed,"portable.flag")))return Path.Combine(managed,"Dados");
        }
        return Path.Combine(local,"Atualizador");
    }
    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() }, MaxDepth = 32
    };

    // O chamador privilegiado precisará provisionar e validar a raiz protegida.
    // A UI só abre Catalog e Inventory. Operations é exercitado em diretório de teste.
    public static SqliteConnection Open(Database kind,string root)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        string name = kind.ToString().ToLowerInvariant();
        string dir = Path.GetFullPath(root);
        if (new Uri(dir).IsUnc || new DriveInfo(Path.GetPathRoot(dir)!).DriveType == DriveType.Network)
            throw new IOException("É necessário um volume local.");
        Directory.CreateDirectory(dir);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource=Path.Combine(dir,name+".db"), ForeignKeys=true, Pooling=false, DefaultTimeout=5
        }.ToString());
        try
        {
            db.Open();
            using var cmd = db.CreateCommand();
            object? Scalar(string sql) { cmd.CommandText=sql; return cmd.ExecuteScalar(); }
            Scalar("PRAGMA busy_timeout=5000");
            Scalar("PRAGMA foreign_keys=ON");
            Scalar("PRAGMA synchronous=FULL");
            if (Convert.ToInt32(Scalar("PRAGMA foreign_keys")) != 1 ||
                Convert.ToInt32(Scalar("PRAGMA synchronous")) != 2 ||
                !string.Equals(Scalar("PRAGMA journal_mode=WAL") as string,"wal",StringComparison.OrdinalIgnoreCase))
                throw new IOException("SQLite não confirmou WAL, FULL e chaves estrangeiras.");
            using var tx = db.BeginTransaction(deferred:false);
            cmd.Transaction=tx;
            int app = Convert.ToInt32(Scalar("PRAGMA application_id"));
            int version = Convert.ToInt32(Scalar("PRAGMA user_version"));
            if (version == 0 && app == 0 && Convert.ToInt32(Scalar("SELECT count(*) FROM sqlite_schema")) == 0)
            {
                using var stream = typeof(Storage).Assembly.GetManifestResourceStream($"Core.Sql.{name}.sql")
                    ?? throw new InvalidDataException("Migração ausente.");
                using var reader = new StreamReader(stream);
                cmd.CommandText=reader.ReadToEnd();
                cmd.ExecuteNonQuery();
                Scalar($"PRAGMA application_id={(int)kind}");
                Scalar("PRAGMA user_version=1");
            }
            else if (version != 1 || app != (int)kind)
                throw new InvalidDataException("Banco ou versão de esquema incompatível.");
            tx.Commit();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal static SqliteCommand Prepare(SqliteConnection db,SqliteTransaction? tx,string sql,
        params (string Key,object Value)[] args)
    {
        var cmd=db.CreateCommand();
        try
        {
            cmd.Transaction=tx;
            cmd.CommandText=sql;
            foreach (var (key,value) in args) cmd.Parameters.AddWithValue("$"+key,value);
            cmd.Prepare();
            return cmd;
        }
        catch { cmd.Dispose(); throw; }
    }

    public static void Save(SqliteConnection db,Snapshot scan)
    {
        using var tx=db.BeginTransaction();
        using var insert=Prepare(db,tx,"INSERT INTO scan VALUES ($id,$utc,$errors,$json)",
            ("id",scan.Generation.ToString("D")),("utc",scan.FinishedUtc.UtcDateTime.ToString("O")),
            ("errors",scan.ErrorCount),("json",JsonSerializer.Serialize(scan,Json)));
        insert.ExecuteNonQuery();
        using var prune=Prepare(db,tx,"DELETE FROM scan WHERE generation IN (SELECT generation FROM scan ORDER BY finished_utc DESC LIMIT -1 OFFSET 10)");
        prune.ExecuteNonQuery();
        tx.Commit();
    }

    public static Snapshot? Latest(SqliteConnection db)
    {
        using var cmd=Prepare(db,null,"SELECT payload FROM scan ORDER BY finished_utc DESC LIMIT 1");
        return cmd.ExecuteScalar() is string s ? JsonSerializer.Deserialize<Snapshot>(s,Json) : null;
    }
}

