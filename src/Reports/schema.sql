CREATE TABLE IF NOT EXISTS reports (
  id TEXT PRIMARY KEY, title TEXT NOT NULL, author TEXT NOT NULL,
  revision INTEGER NOT NULL, source TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS latest_report_events (
  report_id TEXT PRIMARY KEY REFERENCES reports(id), event_id TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS enrollment (
  id INTEGER PRIMARY KEY, department TEXT NOT NULL, course INTEGER NOT NULL,
  students INTEGER NOT NULL CHECK (students >= 0)
);
CREATE TABLE IF NOT EXISTS outbox (
  sequence INTEGER PRIMARY KEY AUTOINCREMENT, event_id TEXT UNIQUE NOT NULL, payload TEXT NOT NULL
);
INSERT OR IGNORE INTO reports VALUES
 ('c1785ff7-9e11-4417-a130-874ce103bdaa', 'Контингент по направлениям', 'Учебный отдел', 1, 'enrollment');
INSERT OR IGNORE INTO enrollment VALUES
 (1,'Прикладная информатика',1,27),(2,'Прикладная информатика',2,24),
 (3,'Программная инженерия',1,31),(4,'Программная инженерия',2,28),
 (5,'Информационные системы',1,26),(6,'Информационные системы',2,23);
