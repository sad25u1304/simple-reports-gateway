using MassTransit;
using SimpleReports.Contracts;

namespace SimpleReports.Projection;

public sealed class DefinitionConsumer(Database db, ILogger<DefinitionConsumer> log) : IConsumer<ReportDefinitionChangedV1>
{
    private static readonly string ApplySql = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "apply.sql"));

    public Task Consume(ConsumeContext<ReportDefinitionChangedV1> context)
    {
        var change = context.Message;
        using var conn = db.Open();
        using var tx = conn.BeginTransaction();
        using var seen = conn.Command("SELECT 1 FROM receipts WHERE event_id=$event", tx, ("$event", change.EventId.ToString()));
        if (seen.ExecuteScalar() != null) return Task.CompletedTask;
        using var upsert = conn.Command(ApplySql, tx, ("$report", change.ReportId.ToString()), ("$title", change.Title),
            ("$author", change.Author), ("$rev", change.Revision));
        var result = upsert.ExecuteNonQuery() == 1 ? "applied" : "superseded";
        using var receipt = conn.Command("""
            INSERT INTO receipts(event_id,report_id,revision,changed_at_utc,processed_at_utc,result)
            VALUES ($event,$report,$rev,$changed,$processed,$result)
            """, tx, ("$event", change.EventId.ToString()), ("$report", change.ReportId.ToString()),
            ("$rev", change.Revision), ("$changed", change.ChangedAtUtc.UtcDateTime.ToString("O")),
            ("$processed", DateTime.UtcNow.ToString("O")), ("$result", result));
        receipt.ExecuteNonQuery();
        tx.Commit();
        log.LogInformation("Consumed {EventId}, report {ReportId}, revision {Revision}, result {Result}",
            change.EventId, change.ReportId, change.Revision, result);
        return Task.CompletedTask;
    }
}
