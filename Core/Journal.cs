using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Core;

// Persistência somente. Não autoriza operações, não dispara chamadas externas.
internal static class Journal
{
    static readonly string[] Before = ["Draft","Approved","BaselineSaved","Downloading","BytesVerified",
        "Extracted","TrustVerified","ReadyToMutate"];
    internal static bool Allowed(string from,string to)
    {
        int i=Array.IndexOf(Before,from);
        if (i>=0) return to is "Cancelled" or "FailedSafe" or "StalePlan" ||
            to == (i+1<Before.Length ? Before[i+1] : "Mutating");
        return from switch
        {
            "Mutating" => to is "Staged" or "Verifying" or "InterruptedUnknown",
            "Staged" => to is "BindingRequested" or "InterruptedUnknown",
            "BindingRequested" => to is "Verifying" or "InterruptedUnknown",
            "Verifying" => to is "Succeeded" or "NoBindingChange" or "RebootPending" or "RollbackPending" or "InterruptedUnknown",
            "RebootPending" => to is "Verifying",
            "RollbackPending" => to is "RollingBack",
            "RollingBack" => to is "RolledBack" or "ManualRecovery" or "InterruptedUnknown",
            "InterruptedUnknown" => to is "Reconciling",
            "Reconciling" => to is "Verifying" or "ManualRecovery" or "RollbackPending",
            _ => false
        };
    }
    internal static void Draft(SqliteConnection db,string id,string key,string owner,string hash,Guid snapshot)
    {
        using var tx=db.BeginTransaction();
        string utc=DateTime.UtcNow.ToString("O");
        using var cmd=Storage.Prepare(db,tx,@"INSERT INTO operation
            (id,idempotency_key,owner_sid,plan_hash,snapshot_id,state,revision,created_at,updated_at)
            VALUES ($id,$key,$owner,$hash,$snapshot,'Draft',0,$utc,$utc)",
            ("id",id),("key",key),("owner",owner),("hash",hash),("snapshot",snapshot.ToString("D")),("utc",utc));
        cmd.ExecuteNonQuery();
        Append(db,tx,id,1,"Draft",utc,"{}");
        tx.Commit();
    }
    internal static void Advance(SqliteConnection db,string id,long revision,string from,string to,
        JsonElement detail,string? approver=null)
    {
        if (!Allowed(from,to) || (to=="Approved" && string.IsNullOrWhiteSpace(approver)))
            throw new InvalidOperationException("Transição ou aprovação inválida.");
        using var tx=db.BeginTransaction();
        string utc=DateTime.UtcNow.ToString("O");
        using var cmd=Storage.Prepare(db,tx,@"UPDATE operation SET state=$to,revision=revision+1,updated_at=$utc,
            approver_sid=CASE WHEN $to='Approved' THEN $sid ELSE approver_sid END
            WHERE id=$id AND revision=$rev AND state=$from",
            ("to",to),("utc",utc),("sid",approver ?? ""),("id",id),("rev",revision),("from",from));
        if (cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Estado ou revisão divergente.");
        Append(db,tx,id,checked(revision+2),to,utc,detail.GetRawText());
        tx.Commit();
    }
    internal static void Note(SqliteConnection db,string id,string phase,object detail)
    {
        using var tx=db.BeginTransaction();
        Append(db,tx,id,0,phase,DateTime.UtcNow.ToString("O"),JsonSerializer.Serialize(detail));
        tx.Commit();
    }
    static void Append(SqliteConnection db,SqliteTransaction tx,string id,long seq,string phase,string utc,string json)
    {
        using var cmd=Storage.Prepare(db,tx,@"INSERT INTO journal(operation_id,seq,phase,timestamp_utc,detail_json)
            SELECT $id,COALESCE(MAX(seq),0)+1,$phase,$utc,$json FROM journal WHERE operation_id=$id",("id",id),("phase",phase),("utc",utc),("json",json));
        cmd.ExecuteNonQuery();
    }
}

