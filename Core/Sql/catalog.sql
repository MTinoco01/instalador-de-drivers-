CREATE TABLE artifact (
  sha256 TEXT PRIMARY KEY CHECK(length(sha256)=64 AND sha256 NOT GLOB '*[^0-9a-f]*'),
  bytes INTEGER NOT NULL CHECK(bytes>0),
  expanded_max INTEGER NOT NULL CHECK(expanded_max>0),
  kind TEXT NOT NULL CHECK(kind IN ('cab','zip','7z','exe','msi','bundle')),
  upstream_url TEXT NOT NULL, license_ref TEXT NOT NULL, received_at TEXT NOT NULL
) STRICT;
CREATE TABLE mirror (
  sha256 TEXT NOT NULL REFERENCES artifact(sha256),
  ordinal INTEGER NOT NULL CHECK(ordinal>=0), url TEXT NOT NULL,
  PRIMARY KEY(sha256,ordinal), UNIQUE(sha256,url)
) STRICT;
CREATE TABLE release (
  id TEXT PRIMARY KEY, sha256 TEXT NOT NULL REFERENCES artifact(sha256),
  family_id TEXT NOT NULL, provider TEXT NOT NULL, publisher_policy TEXT NOT NULL,
  scope TEXT NOT NULL CHECK(scope IN ('oem','ihv','microsoft')),
  risk TEXT NOT NULL CHECK(risk IN ('normal','sensitive','critical')),
  stability TEXT NOT NULL CHECK(stability IN ('validated','pilot','hold','revoked')),
  install_kind TEXT NOT NULL CHECK(install_kind IN ('inf','msi','vendor_exe')),
  recipe_id TEXT, CHECK(install_kind='inf' OR recipe_id IS NOT NULL)
) STRICT;
CREATE TABLE inf_target (
  id TEXT PRIMARY KEY, release_id TEXT NOT NULL REFERENCES release(id),
  inf_path TEXT NOT NULL, catalog_path TEXT NOT NULL, class_guid TEXT NOT NULL,
  models_section TEXT NOT NULL, install_section TEXT NOT NULL, role TEXT NOT NULL,
  arch TEXT NOT NULL CHECK(arch IN ('x64','arm64')),
  os_major INTEGER NOT NULL, os_minor INTEGER NOT NULL,
  min_build INTEGER NOT NULL, max_build INTEGER,
  product_type INTEGER, suite_mask INTEGER,
  major INTEGER NOT NULL CHECK(major BETWEEN 0 AND 65535),
  minor INTEGER NOT NULL CHECK(minor BETWEEN 0 AND 65535),
  build INTEGER NOT NULL CHECK(build BETWEEN 0 AND 65535),
  revision INTEGER NOT NULL CHECK(revision BETWEEN 0 AND 65535),
  driver_date TEXT NOT NULL,
  certification TEXT NOT NULL CHECK(certification IN ('whcp','attestation','inbox','signed','unknown')),
  certification_ref TEXT, CHECK(max_build IS NULL OR max_build>=min_build),
  CHECK(certification<>'whcp' OR certification_ref IS NOT NULL)
) STRICT;
CREATE TABLE match_id (
  target_id TEXT NOT NULL REFERENCES inf_target(id),
  model_entry INTEGER NOT NULL CHECK(model_entry>=0),
  ordinal INTEGER NOT NULL CHECK(ordinal>=0), normalized_id TEXT NOT NULL,
  inf_kind TEXT NOT NULL CHECK(inf_kind IN ('hardware','compatible')),
  PRIMARY KEY(target_id,model_entry,ordinal)
) STRICT;
CREATE INDEX match_lookup ON match_id(normalized_id,target_id);
CREATE TABLE oem_scope (
  target_id TEXT NOT NULL REFERENCES inf_target(id),
  vendor_key TEXT NOT NULL, model_key TEXT NOT NULL, sku_key TEXT NOT NULL,
  PRIMARY KEY(target_id,vendor_key,model_key,sku_key)
) STRICT;
CREATE TABLE dependency (
  release_id TEXT NOT NULL REFERENCES release(id),
  prerequisite_id TEXT NOT NULL REFERENCES release(id),
  relation TEXT NOT NULL CHECK(relation IN ('requires','extension','software_component')),
  CHECK(release_id<>prerequisite_id), PRIMARY KEY(release_id,prerequisite_id,relation)
) STRICT;
CREATE TABLE revocation (
  id TEXT PRIMARY KEY, subject_kind TEXT NOT NULL, subject_key TEXT NOT NULL,
  reason TEXT NOT NULL, effective_at TEXT NOT NULL
) STRICT;
CREATE INDEX revoked_subject ON revocation(subject_kind,subject_key);
