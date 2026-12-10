using System.Text.Json;
using MassTransit;
using SimpleReports.Contracts;

namespace SimpleReports.Source;

public sealed class OutboxPublisher(Database db, IBus bus, ILogger<OutboxPublisher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await PublishNext(stoppingToken)) continue;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "Outbox delivery deferred");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            await Task.Delay(350, stoppingToken);
        }
    }

    private async Task<bool> PublishNext(CancellationToken token)
    {
        using var conn = db.Open();
        using var fetch = conn.Command("SELECT payload FROM outbox ORDER BY sequence LIMIT 1");
        if (fetch.ExecuteScalar() is not string payload) return false;
        var change = JsonSerializer.Deserialize<ReportDefinitionChangedV1>(payload)!;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        await bus.Publish(change, ctx => ctx.MessageId = change.EventId, deadline.Token);
        using var remove = conn.Command("DELETE FROM outbox WHERE event_id=$id", null, ("$id", change.EventId.ToString()));
        remove.ExecuteNonQuery();
        log.LogInformation("Published {EventId} for report {ReportId}", change.EventId, change.ReportId);
        return true;
    }
}
