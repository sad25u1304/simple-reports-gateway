using MassTransit;
using SimpleReports.Contracts;
using SimpleReports.Projection;

var builder = WebApplication.CreateBuilder(args);
var db = new Database(builder.Configuration["DataPath"] ?? "/data/bi.db");
db.Initialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
builder.Services.AddSingleton(db);
builder.Services.AddMassTransit(bus =>
{
    bus.AddConsumer<DefinitionConsumer>();
    bus.UsingRabbitMq((context, cfg) =>
    {
        cfg.ConfigureTransport(builder.Configuration);
        cfg.ReceiveEndpoint("bi.report-definitions.v1", endpoint =>
        {
            endpoint.UseMessageRetry(r => r.Interval(3, TimeSpan.FromSeconds(1)));
            endpoint.ConfigureConsumer<DefinitionConsumer>(context);
        });
    });
});
builder.Services.WaitForBus();
var app = builder.Build();
app.MapHealthChecks("/health");
app.MapGet("/events/{id:guid}", (Guid id) =>
{
    using var conn = db.Open();
    using var cmd = conn.Command("""
        SELECT report_id, revision, changed_at_utc, processed_at_utc, result FROM receipts WHERE event_id=$id
        """, null, ("$id", id.ToString()));
    using var r = cmd.ExecuteReader();
    if (!r.Read()) return Results.NotFound(new { error = "receipt_not_found" });
    return Results.Ok(new { eventId = id, reportId = r.GetString(0), revision = r.GetInt32(1),
        changedAtUtc = r.GetString(2), processedAtUtc = r.GetString(3), result = r.GetString(4) });
});
app.MapGet("/projections/{id:guid}", (Guid id) =>
{
    using var conn = db.Open();
    using var cmd = conn.Command("SELECT title, author, revision FROM projections WHERE report_id=$id",
        null, ("$id", id.ToString()));
    using var r = cmd.ExecuteReader();
    if (!r.Read()) return Results.NotFound(new { error = "projection_not_found" });
    return Results.Ok(new { reportId = id, title = r.GetString(0), author = r.GetString(1), revision = r.GetInt32(2) });
});
app.Run();
