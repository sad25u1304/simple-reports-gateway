"""Offline checks against the same SQLite schema and projection statement as the C# services."""
import pathlib
import sqlite3
import unittest

SRC = pathlib.Path(__file__).resolve().parents[1] / "src"


class StorageTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(":memory:")
        self.addCleanup(self.db.close)

    def test_seed_restart_and_totals(self):
        schema = (SRC / "Reports/schema.sql").read_text()
        self.db.executescript(schema)
        self.db.executescript(schema)
        self.assertEqual(self.db.execute("SELECT COUNT(*) FROM reports").fetchone(), (1,))
        self.assertEqual(self.db.execute("SELECT COUNT(*), SUM(students) FROM enrollment").fetchone(), (6, 159))

    def test_projection_order(self):
        self.db.executescript((SRC / "Projection/schema.sql").read_text())
        apply = (SRC / "Projection/apply.sql").read_text()
        for rev, updated in [(3, 1), (2, 0), (3, 0), (4, 1)]:
            cursor = self.db.execute(apply, dict(report="r", title=str(rev), author="A", rev=rev))
            self.assertEqual(cursor.rowcount, updated)
        self.assertEqual(self.db.execute("SELECT title, revision FROM projections").fetchone(), ("4", 4))

    def test_receipt_identity(self):
        self.db.executescript((SRC / "Projection/schema.sql").read_text())
        sql = "INSERT INTO receipts VALUES ('event','report',2,'utc','utc','applied')"
        self.db.execute(sql)
        with self.assertRaises(sqlite3.IntegrityError):
            self.db.execute(sql)


if __name__ == "__main__":
    unittest.main()
