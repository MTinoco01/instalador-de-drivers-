CREATE TABLE operation (
  id TEXT PRIMARY KEY, idempotency_key TEXT NOT NULL UNIQUE,
  owner_sid TEXT NOT NULL, approver_sid TEXT,
  plan_hash TEXT NOT NULL, snapshot_id TEXT NOT NULL,
  state TEXT NOT NULL, revision INTEGER NOT NULL CHECK(revision>=0),
  created_at TEXT NOT NULL, updated_at TEXT NOT NULL
) STRICT;
CREATE TABLE backup (
  id TEXT PRIMARY KEY, operation_id TEXT REFERENCES operation(id),
  package_identity TEXT NOT NULL, manifest_hash TEXT NOT NULL,
  status TEXT NOT NULL CHECK(status IN ('prepared','verified','degraded','retired')),
  created_at TEXT NOT NULL, pinned_until TEXT
) STRICT;
CREATE TABLE operation_item (
  operation_id TEXT NOT NULL REFERENCES operation(id),
  item_id TEXT NOT NULL, local_instance_id TEXT NOT NULL, target_id TEXT NOT NULL,
  expected_sha256 TEXT NOT NULL, baseline_json TEXT NOT NULL,
  backup_id TEXT REFERENCES backup(id), state TEXT NOT NULL, observed_json TEXT,
  PRIMARY KEY(operation_id,item_id)
) STRICT;
CREATE TABLE journal (
  operation_id TEXT NOT NULL REFERENCES operation(id),
  seq INTEGER NOT NULL CHECK(seq>=1), item_id TEXT, phase TEXT NOT NULL,
  timestamp_utc TEXT NOT NULL, detail_json TEXT NOT NULL,
  PRIMARY KEY(operation_id,seq),
  FOREIGN KEY(operation_id,item_id) REFERENCES operation_item(operation_id,item_id)
) STRICT;
CREATE TABLE transfer (
  id TEXT PRIMARY KEY, expected_sha256 TEXT NOT NULL, mirror_ordinal INTEGER NOT NULL,
  state TEXT NOT NULL, bits_job_guid TEXT, etag TEXT, persisted_bytes INTEGER NOT NULL,
  attempt INTEGER NOT NULL, next_retry_utc TEXT, last_error_json TEXT
) STRICT;
