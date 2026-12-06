import {DatabaseSync} from 'node:sqlite';
import {readFileSync,mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import assert from 'node:assert/strict';
const dir=mkdtempSync(join(tmpdir(),'atualizador-test-'));
try {
  for(const [name,expected] of Object.entries({
    catalog:'artifact dependency inf_target match_id mirror oem_scope release revocation',
    operations:'backup journal operation operation_item transfer', inventory:'scan'
  })) {
    const db=new DatabaseSync(join(dir,name+'.db'));
    try {
      db.exec('PRAGMA foreign_keys=ON; PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; BEGIN IMMEDIATE');
      db.exec(readFileSync(new URL('../Core/Sql/'+name+'.sql',import.meta.url),'utf8'));
      db.exec('COMMIT');
      assert.equal(db.prepare('pragma journal_mode').get().journal_mode,'wal');
      assert.equal(db.prepare("select group_concat(name,' ') as names from (select name from sqlite_schema where type='table' order by name)").get().names,expected);
      if(name==='catalog'){
        const hash='a'.repeat(64);
        const insert=db.prepare("insert into artifact values (?,1,2,'cab','local','lic','2026-01-01')");
        assert.throws(()=>insert.run(hash.toUpperCase()),/CHECK/);
        assert.throws(()=>db.prepare("insert into mirror values (?,0,'local')").run(hash),/FOREIGN KEY/);
        insert.run(hash);
        db.prepare("insert into mirror values (?,0,'local')").run(hash);
        assert.throws(()=>db.prepare("insert into mirror values (?,1,'local')").run(hash),/UNIQUE/);
      } else if(name==='operations'){
        db.exec("insert into operation values ('op','key','sid',NULL,'hash','scan','Draft',0,'t','t')");
        db.exec("begin; update operation set revision=1,state='Approved'");
        assert.throws(()=>db.exec("insert into journal values ('op',1,'missing','Approved','t','{}')"),/FOREIGN KEY/);
        db.exec('rollback');
        assert.equal(db.prepare('select revision from operation').get().revision,0);
      } else assert.throws(()=>db.exec("insert into scan values ('g','t',0,'bad')"),/CHECK/);
      assert.deepEqual(db.prepare('pragma foreign_key_check').all(),[]);
      assert.equal(db.prepare('pragma integrity_check').get().integrity_check,'ok');
      console.log(name+' OK');
    } finally {db.close()}
  }
} finally {rmSync(dir,{recursive:true,force:true})}
