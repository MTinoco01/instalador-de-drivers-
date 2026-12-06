CREATE TABLE scan (
  generation TEXT PRIMARY KEY,
  finished_utc TEXT NOT NULL,
  errors INTEGER NOT NULL CHECK(errors>=0),
  payload TEXT NOT NULL CHECK(json_valid(payload))
) STRICT;
CREATE INDEX recent_scan ON scan(finished_utc DESC);
