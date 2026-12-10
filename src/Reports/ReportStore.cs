using System.Text.Json;
using SimpleReports.Contracts;

namespace SimpleReports.Source;

public sealed record EditDefinition(string? Title, string? Author, int ExpectedRevision);
public sealed record ReportRow(string Department, int Students);

public sealed class ReportStore(Database db, ILogger<ReportStore> log)
{
    public IResult Read(Guid id)
    {
        using var conn = db.Open();
        using var tx = conn.BeginTransaction(deferred: true);
        using var report = conn.Command("""
            SELECT r.title, r.author, r.revision, r.source, e.event_id
            FROM reports AS r LEFT JOIN latest_report_events AS e ON e.report_id = r.id
            WHERE r.id=$id
            """,
            tx, ("$id", id.ToString()));
        using var reader = report.ExecuteReader();
        if (!reader.Read()) return Results.NotFound(new { error = "report_not_found" });
        var title = reader.GetString(0);
        var author = reader.GetString(1);
        var revision = reader.GetInt32(2);
        var source = reader.GetString(3);
        var lastEventId = reader.IsDBNull(4) ? null : reader.GetString(4);
        reader.Close();

        using var counts = conn.Command("""
            SELECT department, SUM(students) FROM enrollment
            GROUP BY department ORDER BY SUM(students) DESC, department
            """, tx);
        using var rowsReader = counts.ExecuteReader();
        var rows = new List<ReportRow>();
        while (rowsReader.Read())
            rows.Add(new(rowsReader.GetString(0), rowsReader.GetInt32(1)));
        return Results.Ok(new { reportId = id, title, author, revision, source, lastEventId, rows, total = rows.Sum(r => r.Students) });
    }

    public IResult Edit(Guid id, EditDefinition edit)
    {
        var title = edit.Title?.Trim();
        var author = edit.Author?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 120 || string.IsNullOrEmpty(author)
            || author.Length > 80 || edit.ExpectedRevision < 1)
            return Results.BadRequest(new { error = "invalid_definition" });

        using var conn = db.Open();
        using var tx = conn.BeginTransaction();
        using var current = conn.Command("SELECT revision, title, author FROM reports WHERE id=$id",
            tx, ("$id", id.ToString()));
        using var reader = current.ExecuteReader();
        if (!reader.Read()) return Results.NotFound(new { error = "report_not_found" });
        var revision = reader.GetInt32(0);
        if (revision != edit.ExpectedRevision)
            return Results.Conflict(new { error = "revision_conflict", revision });
        if (title == reader.GetString(1) && author == reader.GetString(2))
            return Results.Conflict(new { error = "no_changes", revision });
        reader.Close();

        var change = new ReportDefinitionChangedV1(Guid.NewGuid(), id, DateTimeOffset.UtcNow, revision + 1, title, author);
        using var update = conn.Command("""
            UPDATE reports SET title=$title, author=$author, revision=$rev WHERE id=$id;
            INSERT INTO latest_report_events(report_id, event_id) VALUES ($id, $event)
            ON CONFLICT(report_id) DO UPDATE SET event_id=excluded.event_id;
            """, tx, ("$title", title), ("$author", author), ("$rev", change.Revision), ("$id", id.ToString()),
            ("$event", change.EventId.ToString()));
        update.ExecuteNonQuery();
        using var enqueue = conn.Command("INSERT INTO outbox(event_id,payload) VALUES ($event,$payload)",
            tx, ("$event", change.EventId.ToString()), ("$payload", JsonSerializer.Serialize(change)));
        enqueue.ExecuteNonQuery();
        tx.Commit();
        log.LogInformation("Saved report {ReportId} revision {Revision}, queued {EventId}", id, change.Revision, change.EventId);
        return Results.Ok(new { change.EventId, reportId = id, change.Revision, change.ChangedAtUtc });
    }
}
