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
            "Staged" => to is "BindingRequested" or "Verifying" or "InterruptedUnknown",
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
        JsonElement detail,string? approver=null,string? observed=null)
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
        using var item=Storage.Prepare(db,tx,@"UPDATE operation_item SET state=$state,
            observed_json=coalesce(nullif($observed,''),observed_json) WHERE operation_id=$id",
            ("state",to),("observed",observed??""),("id",id));
        int changed=item.ExecuteNonQuery();
        if(observed!=null && changed!=1)throw new InvalidDataException("Item de operação ausente ou ambíguo.");
        Append(db,tx,id,checked(revision+2),to,utc,detail.GetRawText());
        if(to=="Succeeded")CompleteDirectedRestore(db,tx,id,utc);
        tx.Commit();
    }
    // A conclusão do novo vínculo e a baixa da pendência original são indivisíveis.
    static void CompleteDirectedRestore(SqliteConnection db,SqliteTransaction tx,string restored,string utc)
    {
        using var query=Storage.Prepare(db,tx,@"SELECT o.id FROM journal j
            JOIN backup b ON b.id=json_extract(j.detail_json,'$.restoreBackup')
            JOIN operation o ON o.id=b.operation_id AND o.state='RollbackPending'
            JOIN operation_item old ON old.operation_id=o.id AND old.backup_id=b.id
            JOIN operation_item fresh ON fresh.operation_id=j.operation_id
                AND fresh.local_instance_id=old.local_instance_id AND fresh.expected_sha256=b.package_identity
            WHERE j.operation_id=$id AND j.phase='Approved'",("id",restored));
        if(query.ExecuteScalar() is not string parent)return;
        string detail=JsonSerializer.Serialize(new{restoreOperation=restored});
        foreach(string next in new[]{"RollingBack","RolledBack"})
        {
            using var update=Storage.Prepare(db,tx,@"UPDATE operation SET state=$next,updated_at=$utc,revision=revision+1 WHERE id=$id",
                ("next",next),("utc",utc),("id",parent));
            update.ExecuteNonQuery();
            using var item=Storage.Prepare(db,tx,"UPDATE operation_item SET state=$next WHERE operation_id=$id",("next",next),("id",parent));
            item.ExecuteNonQuery();
            Append(db,tx,parent,0,next,utc,detail);
        }
    }

    internal static void RequireClosedPoints(SqliteConnection db)
    {
        using var query=Storage.Prepare(db,null,@"SELECT j.operation_id FROM journal j
            WHERE j.phase='RestoreBeginIntent' AND NOT EXISTS
            (SELECT 1 FROM journal r WHERE r.operation_id=j.operation_id AND r.seq>j.seq AND
                ((r.phase='RestoreEndReceipt' AND json_extract(r.detail_json,'$.code')=0)
                OR (r.phase='RestoreBeginReceipt' AND json_extract(r.detail_json,'$.status')<>0)))
            LIMIT 1");
        if(query.ExecuteScalar() is string id)
            throw new InvalidOperationException("Ponto de restauração sem encerramento comprovado. Revisão manual necessária para a operação "+id);
    }

    internal static void RequireAvailable(SqliteConnection db,Guid? restore)
    {
        using var cmd=Storage.Prepare(db,null,@"SELECT o.state,i.backup_id FROM operation o
            LEFT JOIN operation_item i ON i.operation_id=o.id WHERE o.state NOT IN
            ('Succeeded','NoBindingChange','FailedSafe','Cancelled','StalePlan','RolledBack','ManualRecovery')");
        using var rows=cmd.ExecuteReader();
        bool pending=false,matching=false;
        while(rows.Read())
        {
            if(rows.GetString(0)!="RollbackPending")throw new InvalidOperationException("Reconcilie a operação pendente antes de continuar.");
            pending=true;
            if(!rows.IsDBNull(1) && restore?.ToString("N")==rows.GetString(1))matching=true;
        }
        if(pending && !matching)throw new InvalidOperationException("Há recuperação pendente. Consulte o histórico e restaure o backup indicado.");
    }

    internal static bool CanVerifyAfterRestart(SqliteConnection db,string id,long? boot)
    {
        using var cmd=Storage.Prepare(db,null,@"SELECT json_extract(detail_json,'$.boot') FROM journal
            WHERE operation_id=$id AND phase='Mutating' ORDER BY seq DESC LIMIT 1",("id",id));
        return cmd.ExecuteScalar() is long previous && previous>0 && boot>previous;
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

