CREATE TABLE IF NOT EXISTS projections (
  report_id TEXT PRIMARY KEY, title TEXT NOT NULL, author TEXT NOT NULL, revision INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS receipts (
  event_id TEXT PRIMARY KEY, report_id TEXT NOT NULL, revision INTEGER NOT NULL,
  changed_at_utc TEXT NOT NULL, processed_at_utc TEXT NOT NULL, result TEXT NOT NULL
);
