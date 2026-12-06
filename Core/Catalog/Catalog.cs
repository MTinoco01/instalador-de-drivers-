using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text.Json;

namespace Core;

public sealed record CatalogView(Target[] Targets,Revocation[] Revocations);
public static class Catalog
{
    public static string Blob(string hash,string? root=null)
    {
        if(hash.Length!=64 || hash.Any(c=>!char.IsAsciiHexDigit(c))) throw new InvalidDataException("SHA-256 inválido.");
        return Path.Combine(root??Storage.UserRoot,"Packages",hash.ToLowerInvariant()+".zip");
    }
    internal static void Exec(SqliteConnection db,SqliteTransaction tx,string sql,params (string,object)[] values)
    {
        using var cmd=Storage.Prepare(db,tx,sql,values);
        cmd.ExecuteNonQuery();
    }
    public static void Revoke(string kind,string key,string reason,string? root=null)
    {
        if(kind is not ("release" or "target" or "artifact" or "provider") || string.IsNullOrWhiteSpace(key) ||
            string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Revogação inválida.");
        using var db=Storage.Open(Database.Catalog,root??Storage.UserRoot);
        using var tx=db.BeginTransaction();
        Exec(db,tx,"INSERT INTO revocation VALUES($id,$kind,$key,$why,$utc)",("id",Guid.NewGuid().ToString("N")),
            ("kind",kind),("key",key),("why",reason),("utc",DateTime.UtcNow.ToString("O")));
        tx.Commit();
    }
    internal static void Store(string root,Target[] targets,long expanded,string origin)
    {
        using var db=Storage.Open(Database.Catalog,root);
        using var tx=db.BeginTransaction();
        foreach(var t in targets)
        {
            Exec(db,tx,@"INSERT INTO artifact VALUES($hash,$size,$max,'zip',$origin,'Consultar licença do fornecedor',$utc)
                ON CONFLICT(sha256) DO NOTHING",("hash",t.Hash),("size",t.Bytes),("max",expanded),
                ("origin",origin),("utc",DateTime.UtcNow.ToString("O")));
            Exec(db,tx,@"INSERT INTO mirror VALUES($h,0,$url) ON CONFLICT(sha256,ordinal) DO NOTHING",
                ("h",t.Hash),("url","local:sha256/"+t.Hash));
            Exec(db,tx,@"INSERT INTO release VALUES($id,$h,$family,$provider,'windows-driver',$scope,$risk,'pilot','inf',NULL)
                ON CONFLICT(id) DO NOTHING",("id",t.Release),("h",t.Hash),("family",t.ClassGuid.ToString("B")),
                ("provider",t.Provider),("scope",t.Scope),("risk",t.Risk));
            var v=t.Version;
            Exec(db,tx,@"INSERT INTO inf_target VALUES($id,$release,$inf,$cat,$class,$models,$section,$role,$arch,
                $major,$minor,$min,NULL,$product,$suite,$a,$b,$c,$d,$date,'unknown',NULL) ON CONFLICT(id) DO NOTHING",
                ("id",t.Id),("release",t.Release),("inf",t.Inf),("cat",t.Cat),("class",t.ClassGuid.ToString("B")),
                ("models",t.Models),("section",t.Section),("role",t.Role),("arch",t.Arch),
                ("major",t.Major),("minor",t.Minor),("min",t.MinBuild),("product",(object?)t.Product??DBNull.Value),
                ("suite",(object?)t.Suite??DBNull.Value),("a",v.Major),("b",v.Minor),("c",v.Build),("d",v.Revision),
                ("date",t.Date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)));
            foreach(var id in t.Ids)
                Exec(db,tx,@"INSERT INTO match_id VALUES($id,0,$n,$value,$kind)
                    ON CONFLICT(target_id,model_entry,ordinal) DO NOTHING",("id",t.Id),("n",id.Position),
                    ("value",id.Value.ToUpperInvariant()),("kind",id.Kind));
        }
        tx.Commit();
    }
    public static CatalogView Read(string? root=null,MatchRequest? query=null,string? release=null)
    {
        using var db=Storage.Open(Database.Catalog,root??Storage.UserRoot);
        using var tx=db.BeginTransaction(deferred:true);
        var ids=new Dictionary<string,List<ModelId>>();
        var scopes=new Dictionary<string,List<Oem>>();
        var deps=new Dictionary<string,List<string>>();
        var rev=new List<Revocation>();
        var items=new List<Target>();
        string tokens="[]";
        if(query!=null)
        {
            query.Validate();
            tokens=JsonSerializer.Serialize(query.Hardware.Concat(query.Compatible).Select(x=>x.ToUpperInvariant()));
        }
        string filter=query!=null ? " AND t.id IN (SELECT target_id FROM match_id WHERE normalized_id IN (SELECT value FROM json_each($tokens)))" :
            release!=null ? " AND t.release_id=$release" : "";
        void Rows(string sql,Action<SqliteDataReader> add,bool filtered=false)
        {
            (string,object)[] args=filtered && query!=null ? [("tokens",tokens)] :
                filtered && release!=null ? [("release",release)] : [];
            using var cmd=Storage.Prepare(db,tx,sql,args);
            using var r=cmd.ExecuteReader();
            while(r.Read()) add(r);
        }
        Rows("SELECT subject_kind,subject_key,reason,effective_at FROM revocation ORDER BY id",r=>
            rev.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),DateTimeOffset.Parse(r.GetString(3),CultureInfo.InvariantCulture))));
        Rows("SELECT target_id,vendor_key,model_key,sku_key FROM oem_scope ORDER BY 1,2,3,4",r=>{
            string id=r.GetString(0); if(!scopes.ContainsKey(id)) scopes[id]=[];
            scopes[id].Add(new(r.GetString(1),r.GetString(2),r.GetString(3)));
        });
        Rows("SELECT release_id,prerequisite_id FROM dependency ORDER BY 1,2",r=>{
            string id=r.GetString(0); if(!deps.ContainsKey(id)) deps[id]=[]; deps[id].Add(r.GetString(1));
        });
        Rows("SELECT t.id,m.normalized_id,m.inf_kind,m.ordinal FROM inf_target t JOIN match_id m ON m.target_id=t.id WHERE 1"+
            filter+" ORDER BY t.id,m.model_entry,m.ordinal",r=>{
            string id=r.GetString(0); if(!ids.ContainsKey(id)) ids[id]=[];
            ids[id].Add(new(r.GetString(1),r.GetString(2),r.GetInt32(3)));
        },true);
        Rows(@"SELECT t.id,t.release_id,r.sha256,t.inf_path,t.catalog_path,t.models_section,t.install_section,r.provider,
            t.class_guid,t.arch,t.os_major,t.os_minor,t.min_build,t.max_build,t.driver_date,t.major,t.minor,t.build,t.revision,
            t.role,t.product_type,t.suite_mask,r.scope,r.risk,r.stability,t.certification,a.bytes,t.certification_ref
            FROM inf_target t JOIN release r ON r.id=t.release_id JOIN artifact a ON a.sha256=r.sha256 WHERE 1"+filter+" ORDER BY t.id",r=>{
            string S(int i)=>r.GetString(i);
            int I(int i)=>r.GetInt32(i);
            int? N(int i)=>r.IsDBNull(i)?null:I(i);
            items.Add(new(S(0),S(1),S(2),S(3),S(4),S(5),S(6),S(7),Guid.Parse(S(8)),S(9),I(10),I(11),I(12),N(13),
                DateOnly.ParseExact(S(14),"yyyy-MM-dd",CultureInfo.InvariantCulture),new Version(I(15),I(16),I(17),I(18)),
                ids.GetValueOrDefault(S(0))?.ToArray()??[],S(19),N(20),N(21),S(22),S(23),S(24),S(25),
                scopes.GetValueOrDefault(S(0))?.ToArray()??[],deps.GetValueOrDefault(S(1))?.ToArray()??[],
                r.GetInt64(26),r.IsDBNull(27)?null:S(27)));
        },true);
        tx.Commit();
        return new(items.ToArray(),rev.ToArray());
    }
}
