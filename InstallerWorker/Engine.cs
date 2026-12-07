using Core;
using Microsoft.Data.Sqlite;
using System.ComponentModel;
using System.Diagnostics;
using System.Management;

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class Engine
{
    record Backup(Guid Id,string Operation,Device Device,string Inf,string Cat,Dictionary<string,string> Files);
    record Goal(string Instance,string? InfHash,string? Section,string? Provider,string? Version,DateOnly? Date,bool Remove);
    static string Root=>Broker.StateRoot;
    static string Backups=>Path.Combine(Root,"Backups");
    static string WindowsInf=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"INF");
    static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int MessageBoxW(nint parent,string message,string title,uint flags);
    static void Confirm(string message)
    {
        if(MessageBoxW(0,message,"Atualizador · autorização administrativa",0x00050134)!=6)
            throw new OperationCanceledException("Operação cancelada.");
    }
    static void Require(bool ok,string why){if(!ok) throw new InvalidOperationException(why);}
    static bool Published(string? name)=>name!=null && Regex.IsMatch(name,@"\Aoem[0-9]{1,8}\.inf\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static string InfHash(string name)
    {
        Require(Published(name),"A recuperação exige um INF OEM exportável.");
        return NativeTrust.Sha(Path.Combine(WindowsInf,name));
    }
    static Device Get(Snapshot s,string instance)=>s.Devices.Single(d=>Eq.Equals(d.InstanceId,instance));
    static void Same(Snapshot s,string id,string baseline)
    {
        Require(s.ErrorCount==0 && Broker.Baseline(Get(s,id))==baseline,"O estado mudou ou a leitura falhou. Faça nova varredura.");
    }
    static string Pnp(params string[] args)
    {
        var info=new ProcessStartInfo(WindowsHost.PnpPath){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            WorkingDirectory=Environment.SystemDirectory};
        foreach(string arg in args) info.ArgumentList.Add(arg);
        using var p=Process.Start(info)??throw new IOException();
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        // Nunca interromper pnputil no meio de uma mutação.
        p.WaitForExit();
        string text=stdout.Result+"\n"+stderr.Result;
        if(p.ExitCode is not (0 or 3010)) throw new IOException($"PnPUtil PROCESS_EXIT {p.ExitCode}. "+text[..Math.Min(1500,text.Length)]);
        return p.ExitCode.ToString();
    }
    static Dictionary<string,string> Hashes(string root)=>Archives.Files(root)
        .ToDictionary(p=>Path.GetRelativePath(root,p),NativeTrust.Sha,Eq);
    static Backup Export(SqliteConnection db,string op,Device d)
    {
        Require(Published(d.InfPath),"Sem driver OEM exportável. Instalação bloqueada pela política de backup obrigatório.");
        Guid id=Guid.NewGuid();
        string folder=Path.Combine(Backups,id.ToString("N")),files=Path.Combine(folder,"files");
        Directory.CreateDirectory(files);Archives.Ordinary(files);
        Journal.Note(db,op,"ExportIntent",new{id,d.InfPath});
        string code=Pnp("/export-driver",d.InfPath!,files);
        var hashes=Hashes(files);
        string inf=hashes.Keys.Single(x=>x.EndsWith(".inf",StringComparison.OrdinalIgnoreCase));
        string cat=hashes.Keys.Single(x=>x.EndsWith(".cat",StringComparison.OrdinalIgnoreCase));
        Require(hashes[inf]==InfHash(d.InfPath!),"O INF exportado diverge do vínculo.");
        NativeTrust.Package(files,Archives.Inside(files,cat));
        var backup=new Backup(id,op,d,inf,cat,hashes);
        string path=Path.Combine(folder,"manifest.json");
        Manifests.Atomic(path,JsonSerializer.SerializeToUtf8Bytes(backup,Manifests.Wire));
        using(var tx=db.BeginTransaction())
        {
            Catalog.Exec(db,tx,"INSERT INTO backup VALUES($id,$op,$pkg,$hash,'verified',$now,NULL)",
                ("id",id.ToString("N")),("op",op),("pkg",hashes[inf]),("hash",NativeTrust.Sha(path)),("now",DateTime.UtcNow.ToString("O")));
            tx.Commit();
        }
        Journal.Note(db,op,"ExportReceipt",new{id,code});
        return Load(db,id);
    }
    static Backup Load(SqliteConnection db,Guid id)
    {
        string dir=Path.Combine(Backups,id.ToString("N")),path=Path.Combine(dir,"manifest.json");
        Archives.Ordinary(path);
        using var cmd=Storage.Prepare(db,null,"SELECT manifest_hash FROM backup WHERE id=$id AND status='verified'",("id",id.ToString("N")));
        Require((cmd.ExecuteScalar() as string)==NativeTrust.Sha(path),"Manifesto de backup inválido.");
        var b=JsonSerializer.Deserialize<Backup>(File.ReadAllBytes(path),Manifests.Wire)??throw new InvalidDataException();
        string files=Path.Combine(dir,"files");
        var actual=Hashes(files);
        Require(b.Id==id && actual.Count==b.Files.Count && b.Files.All(x=>actual.TryGetValue(x.Key,out var h)&&h==x.Value),"Backup alterado.");
        NativeTrust.Package(files,Archives.Inside(files,b.Cat));
        return b;
    }
    static Manifest<CatalogView> CheckPublication(Request r,byte[] bytes,bool approve)
    {
        byte[] der=Convert.FromBase64String(r.Key);
        using var key=ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(der,out int length);
        Require(length==der.Length,"Chave inválida.");
        string pin=Path.Combine(Root,"catalog-public.der"),floor=Path.Combine(Root,"revision.txt");
        if(File.Exists(pin)) Require(File.ReadAllBytes(pin).SequenceEqual(der),"A chave do catálogo mudou.");
        else
        {
            Require(approve,"Chave não provisionada.");
            Confirm("Primeiro uso. Compare esta impressão SHA-256 com a exibida na interface antes de confiar na chave local.\n\n"+Convert.ToHexString(SHA256.HashData(der)));
            Manifests.Atomic(pin,der);
        }
        string[] saved=File.Exists(floor)?File.ReadAllLines(floor):["0",""];
        long min=long.Parse(saved[0]);
        var signed=JsonSerializer.Deserialize<Signed>(bytes,Manifests.Wire)??throw new InvalidDataException();
        var view=Manifests.Verify<CatalogView>(key,signed,"local/approval",min,DateTimeOffset.UtcNow);
        string hash=Manifests.Hash(view.Data);
        Require(view.IssuedUtc>DateTimeOffset.UtcNow.AddMinutes(-10) && (view.Revision>min || saved[1]==hash),"Publicação antiga ou conflitante.");
        if(approve) Manifests.Atomic(floor,System.Text.Encoding.UTF8.GetBytes(view.Revision+"\n"+hash));
        return view;
    }
    static Target Select(Request request,Manifest<CatalogView> view,Snapshot s,Device d)
    {
        var q=MatchRequest.From(d,s.Host,Preference.StabilityFirst);
        var candidate=Matching.Rank(q,view.Data.Targets,view.Data.Revocations,DateTimeOffset.UtcNow).Single(c=>c.Target.Id==request.Target);
        var t=candidate.Target;
        Require(candidate.Decision!="Bloqueado" && candidate.Pair==0 && t.Bytes==request.Bytes && t.ClassGuid==d.ClassGuid &&
            Eq.Equals(t.Provider,d.Provider) && d.DriverDate!=null && Version.TryParse(d.DriverVersion,out _) &&
            d.ActiveProblem==null && !candidate.Reasons.Contains("Modelo OEM não confirmado"),"Candidato bloqueado pela política de instalação.");
        return t;
    }
    static bool Restored(long sequence,string label)
    {
        using var search=new ManagementObjectSearcher(@"root\default","SELECT SequenceNumber,Description FROM SystemRestore");
        search.Options.Timeout=TimeSpan.FromSeconds(10);
        using var result=search.Get();
        foreach(ManagementObject row in result) using(row)
            if(Convert.ToInt64(row["SequenceNumber"])==sequence && Equals(row["Description"],label)) return true;
        return false;
    }
    static bool Achieved(Snapshot s,Goal goal)
    {
        if(s.ErrorCount!=0) return false;
        var d=s.Devices.SingleOrDefault(x=>Eq.Equals(x.InstanceId,goal.Instance));
        if(goal.Remove) return d==null;
        return d!=null && d.Presence==Presence.Present && d.ActiveProblem==null && d.ConfigRet==0 &&
            Published(d.InfPath) && InfHash(d.InfPath!)==goal.InfHash && Eq.Equals(d.InfSection,goal.Section) &&
            Eq.Equals(d.Provider,goal.Provider) && d.DriverVersion==goal.Version && d.DriverDate==goal.Date;
    }
    static string History(SqliteConnection db)
    {
        using var cmd=Storage.Prepare(db,null,@"SELECT o.id,o.state,o.updated_at,coalesce(b.id,'—') FROM operation o
            LEFT JOIN backup b ON b.operation_id=o.id ORDER BY o.updated_at DESC LIMIT 100");
        using var rows=cmd.ExecuteReader();var lines=new List<string>();
        while(rows.Read()) lines.Add($"{rows.GetString(2)}  {rows.GetString(1)}\nOperação {rows.GetString(0)}\nBackup {rows.GetString(3)}");
        return lines.Count==0?"Nenhuma operação registrada.":string.Join("\n\n",lines);
    }
    static string Reconcile(SqliteConnection db)
    {
        var pending=new List<(string Id,string State,long Rev)>();
        using(var cmd=Storage.Prepare(db,null,@"SELECT id,state,revision FROM operation WHERE state NOT IN
            ('Succeeded','NoBindingChange','FailedSafe','Cancelled','StalePlan','RolledBack','ManualRecovery','RollbackPending')"))
        using(var rows=cmd.ExecuteReader()) while(rows.Read()) pending.Add((rows.GetString(0),rows.GetString(1),rows.GetInt64(2)));
        var notes=new List<string>();
        foreach(var row in pending)
        {
            string state=row.State;long rev=row.Rev;
            void Move(string next,object evidence,string? observed=null)
            {
                Journal.Advance(db,row.Id,rev,state,next,JsonSerializer.SerializeToElement(evidence),observed:observed);
                state=next;rev++;
            }
            if(Journal.Allowed(state,"FailedSafe")) {Move("FailedSafe",new{reason="beforeMutation"});continue;}
            if(!Journal.CanVerifyAfterRestart(db,row.Id,BootEvidence.LastStart()))
            {
                notes.Add(row.Id+" · Reinício posterior ainda não comprovado. Reinicie e reconcilie. Se o registro original estiver ausente, solicite revisão manual.");
                continue;
            }
            string file=Path.Combine(Root,"State",row.Id+".goal.json");
            var goal=JsonSerializer.Deserialize<Goal>(File.ReadAllBytes(file))??throw new InvalidDataException();
            var scan=Scanner.Scan();
            Require(scan.ErrorCount==0,"Inventário incompleto. A operação continua pendente.");
            bool ok=Achieved(scan,goal);
            var evidence=new{scan.Generation,ok,afterRestart=true};
            if(state=="RebootPending")Move("Verifying",evidence);
            else
            {
                if(Journal.Allowed(state,"InterruptedUnknown"))Move("InterruptedUnknown",evidence);
                if(state=="InterruptedUnknown")Move("Reconciling",evidence);
                if(state=="Reconciling")Move("Verifying",evidence);
            }
            Move(ok?"Succeeded":"RollbackPending",evidence,JsonSerializer.Serialize(scan,Manifests.Wire));
        }
        notes.Add(History(db));
        return string.Join("\n\n",notes);
    }

    public static async Task<Reply> Probe()
    {
        var lines=new List<string>{"Comunicação autenticada com o auxiliar elevado. Nenhum driver ou ponto de restauração foi alterado."};
        bool ok=true;
        void Check(string label,Func<string> read)
        {
            try{lines.Add("OK · "+label+" · "+read());}
            catch(Exception ex){ok=false;lines.Add("Pendente · "+label+" · "+ex.Message);}
        }
        Check("Sistema",()=>{var h=WindowsHost.Detect();Require(h.Supported,h.Block??"Plataforma incompatível.");return h.Label;});
        Check("SQLite",()=>{var v=Storage.SqliteVersion();Require(Storage.MeetsSqliteMinimum(v),"Versão incompatível.");return v.ToString();});
        Check("SHA-256 da ponte nativa",()=>NativeTrust.Sha(Path.Combine(Broker.ProgramRoot,"NativeBridge.dll")));
        Check("Registro de inicialização",()=>BootEvidence.BeforeMutation().ToString());
        try
        {
            string help=await WindowsHost.ReadPnpHelp();
            Check("PnPUtil",()=>{Require(WindowsHost.HasCommands(help,ActionKind.Install),"Faltam comandos de instalação.");return "exportação e preparação disponíveis";});
        }
        catch(Exception ex){ok=false;lines.Add("Pendente · PnPUtil · "+ex.Message);}
        Check("Restauração do Sistema",()=>{
            using var search=new ManagementObjectSearcher(@"root\default","SELECT SequenceNumber FROM SystemRestore");
            search.Options.Timeout=TimeSpan.FromSeconds(10);
            using var points=search.Get();
            return $"{points.Count} ponto(s) visível(is). A criação de um novo ponto ainda precisa ser comprovada.";
        });
        lines.Add("Este diagnóstico não autoriza instalação. Assinatura, backup e vínculo são verificados por pacote.");
        return new(ok,string.Join("\n",lines));
    }

    public static string Run(Request r,string work,byte[] manifest,string sid)
    {
        using var db=Storage.Open(Database.Operations,Path.Combine(Root,"State"));
        if(r.Action==ActionKind.History) return History(db);
        Journal.RequireClosedPoints(db);
        if(r.Action==ActionKind.Reconcile) return Reconcile(db);
        Require(Storage.MeetsSqliteMinimum(Version.Parse(db.ServerVersion)),"Atualize o SQLite para 3.50.2 ou superior antes de alterar drivers.");
        Journal.RequireAvailable(db,r.Action==ActionKind.Restore?r.Operation:null);
        bool restore=r.Action==ActionKind.Restore,remove=r.Action==ActionKind.RemoveAbsent;
        var scan=Scanner.Scan();
        var platform=WindowsHost.Detect();
        Require(platform.Supported,platform.Block??"Plataforma incompatível.");
        Require(scan.Host.Architecture==platform.SystemArch.ToString().ToLowerInvariant() &&
            Version.Parse(scan.Host.Version)==platform.OS,"O inventário diverge do sistema atual.");
        Require(WindowsHost.HasCommands(WindowsHost.ReadPnpHelp().GetAwaiter().GetResult(),r.Action),
            "O PnPUtil deste Windows não oferece os comandos necessários para a operação.");
        var old=restore?Load(db,r.Operation):null;
        string instance=old?.Device.InstanceId??r.Instance;
        var d=Get(scan,instance);
        string baseline=restore?Broker.Baseline(d):r.Baseline;
        Same(scan,instance,baseline);
        Require(Policy.Risk(d.ClassGuid)=="normal" && Published(d.InfPath) && d.Presence==(remove?Presence.Absent:Presence.Present),
            "Classe, presença ou backup incompatível com a política.");
        string op=(restore?Guid.NewGuid():r.Operation).ToString("N");
        Target? target=null;
        if(!remove)
        {
            var view=CheckPublication(r,manifest,true);
            if(!restore) target=Select(r,view,scan,d);
            else CheckBackupRevocation(old!,view.Data);
        }
        string action=remove?"Remover apenas a instância ausente":restore?"Restaurar o pacote exportado":"Instalar o pacote selecionado";
        string details=target==null?old?.Device.DriverVersion??"":$"{target.Provider} · {target.Version} · {target.Date:yyyy-MM-dd}\nSHA-256 {target.Hash}";
        Confirm($"{action}?\n\n{d.Name}\n{instance}\nAtual {d.DriverVersion} · {d.InfPath}\n{details}\n\nA operação exige backup, assinatura válida e novo ponto de restauração. Pode ser necessário reiniciar. Nenhum reinício automático.");
        Require(DateTimeOffset.UtcNow<=r.Expires,"A autorização expirou.");
        Journal.Draft(db,op,op,sid,Manifests.Hash(r),scan.Generation);
        string state="Draft";long rev=0,sequence=0;
        string label="Atualizador "+op;
        bool opened=false;
        void Move(string next,object? info=null,string? observedJson=null)
        {
            Journal.Advance(db,op,rev,state,next,JsonSerializer.SerializeToElement(info??new{}),sid,observedJson);
            state=next;rev++;
        }
        try
        {
            Move("Approved",new{r.Action,instance,r.Target,baseline,restoreBackup=old?.Id.ToString("N")});
            Manifests.Atomic(Path.Combine(work,"baseline.json"),JsonSerializer.SerializeToUtf8Bytes(scan,Manifests.Wire));
            var backup=Export(db,op,d);
            using(var tx=db.BeginTransaction())
            {
                Catalog.Exec(db,tx,@"INSERT INTO operation_item VALUES($op,'1',$instance,$target,$hash,$base,$backup,'BaselineSaved',NULL)",
                    ("op",op),("instance",instance),("target",target?.Id??r.Action.ToString()),
                    ("hash",target?.Hash??old?.Files[old.Inf]??backup.Files[backup.Inf]),
                    ("base",JsonSerializer.Serialize(d)),("backup",backup.Id.ToString("N")));
                tx.Commit();
            }
            Move("BaselineSaved",new{backup.Id,scan.Generation});
            Move("Downloading",new{source="local"});
            string zip=Path.Combine(work,"package.zip"),tree=Path.Combine(work,"files");
            if(target!=null) Require(NativeTrust.Sha(zip)==target.Hash,"SHA-256 divergente.");
            if(restore) tree=Path.Combine(Backups,old!.Id.ToString("N"),"files");
            Move("BytesVerified");
            if(target!=null) Archives.Extract(zip,tree);
            Move("Extracted");
            string? inf=null;Goal goal;
            if(remove) goal=new(instance,null,null,null,null,null,true);
            else
            {
                inf=Archives.Inside(tree,target?.Inf??old!.Inf);
                string cat=Archives.Inside(tree,target?.Cat??old!.Cat);
                NativeTrust.Package(tree,cat);
                if(target!=null)
                {
                    var parsed=InfReader.Parse(tree,inf,target.Hash,target.Bytes).Single(t=>t.Id==target.Id);
                    Require(parsed.ClassGuid==d.ClassGuid && parsed.Role=="base" && parsed.Arch==scan.Host.Architecture &&
                        parsed.Cat==target.Cat && parsed.Section==target.Section && parsed.Version==target.Version &&
                        parsed.Date==target.Date && Eq.Equals(parsed.Provider,d.Provider) &&
                        parsed.Ids.Any(m=>m.Kind=="hardware" && d.HardwareIds.Contains(m.Value,Eq)) &&
                        parsed.MinBuild<=Version.Parse(scan.Host.Version).Build && parsed.Major==10 && parsed.Minor==0 &&
                        parsed.Product is null or 1 && parsed.Suite is null or 0,"INF divergente.");
                }
                goal=new(instance,NativeTrust.Sha(inf),target?.Section??old!.Device.InfSection,
                    target?.Provider??old!.Device.Provider,target?.Version.ToString()??old!.Device.DriverVersion,
                    target?.Date??old!.Device.DriverDate,false);
                Require(!string.IsNullOrWhiteSpace(goal.Section),"Seção de instalação ausente.");
            }
            Move("TrustVerified");
            Manifests.Atomic(Path.Combine(Root,"State",op+".goal.json"),JsonSerializer.SerializeToUtf8Bytes(goal));
            Journal.Note(db,op,"RestoreBeginIntent",new{label});
            int status=NativeTrust.RestorePoint(label,ref sequence,false);
            opened=status==0 && sequence>0;
            Journal.Note(db,op,"RestoreBeginReceipt",new{status,sequence});
            Require(opened && Restored(sequence,label),"Novo ponto de restauração não comprovado. Operação bloqueada.");
            _=Load(db,backup.Id);
            if(!remove)
            {
                var view=CheckPublication(r,manifest,false);
                if(restore) CheckBackupRevocation(old!,view.Data);else _=Select(r,view,scan,d);
            }
            var fresh=Scanner.Scan();Same(fresh,instance,baseline);
            Require(InfHash(d.InfPath!)==backup.Files[backup.Inf],"O pacote instalado mudou.");
            Move("ReadyToMutate");
            bool reboot=false;
            Move("Mutating",new{r.Action,instance,inf,boot=BootEvidence.BeforeMutation()});
            if(remove)
            {
                Require(Get(Scanner.Scan(),instance).Presence==Presence.Absent,"Dispositivo reconectado.");
                string exit=Pnp("/remove-device",instance);
                reboot=exit=="3010";Journal.Note(db,op,"RemoveReceipt",new{exit});
            }
            else
            {
                string exit=Pnp("/add-driver",inf!);
                Move("Staged",new{exit});
                string published=Directory.EnumerateFiles(WindowsInf,"oem*.inf")
                    .Where(p=>Published(Path.GetFileName(p)) && NativeTrust.Sha(p)==goal.InfHash).Single();
                var afterStage=Scanner.Scan();var applied=Get(afterStage,instance);
                if(!Achieved(afterStage,goal))
                {
                    Same(afterStage,instance,baseline);
                    Move("BindingRequested",new{published,goal.Section});
                    int code=NativeTrust.BindExact(instance,published,goal.Section!,restore,out reboot);
                    Journal.Note(db,op,"BindReceipt",new{code,reboot});
                    if(code!=0) throw new Win32Exception(code);
                }
                reboot|=exit=="3010";
            }
            Move("Verifying");
            var observed=Scanner.Scan();
            Require(observed.ErrorCount==0,"Inventário incompleto após a operação. Reconcilie após reiniciar.");
            bool ok=Achieved(observed,goal);
            string final=reboot?"RebootPending":ok?"Succeeded":"RollbackPending";
            string json=JsonSerializer.Serialize(observed,Manifests.Wire);
            Manifests.Atomic(Path.Combine(work,"observed.json"),System.Text.Encoding.UTF8.GetBytes(json));
            Move(final,new{observed.Generation,ok,reboot},json);
            return $"{final} · operação {op} · backup {backup.Id:N}";
        }
        catch(Exception ex)
        {
            if(Journal.Allowed(state,"FailedSafe")) Move("FailedSafe",new{ex.Message});
            else if(Journal.Allowed(state,"InterruptedUnknown")) Move("InterruptedUnknown",new{ex.Message});
            throw;
        }
        finally
        {
            if(opened)
            {
                Journal.Note(db,op,"RestoreEndIntent",new{sequence});
                int code=NativeTrust.RestorePoint(label,ref sequence,true);
                Journal.Note(db,op,"RestoreEndReceipt",new{sequence,code});
                Require(code==0,"Falha ao encerrar o ponto. Consulte o histórico antes de agir.");
            }
        }
    }
    static void CheckBackupRevocation(Backup backup,CatalogView view)
    {
        string hash=backup.Files[backup.Inf];
        Require(!view.Revocations.Any(r=>r.Effective<=DateTimeOffset.UtcNow &&
            (r.Kind!="provider" && r.Kind!="inf" || Eq.Equals(r.Key,hash) || Eq.Equals(r.Key,backup.Device.Provider))),
            "Não foi possível excluir revogação do backup. Revisão manual necessária.");
    }
}
