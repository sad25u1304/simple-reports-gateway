using MassTransit;
using SimpleReports.Contracts;
using SimpleReports.Source;

var builder = WebApplication.CreateBuilder(args);
var db = new Database(builder.Configuration["DataPath"] ?? "/data/reports.db");
db.Initialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
builder.Services.AddSingleton(db);
builder.Services.AddSingleton<ReportStore>();
builder.Services.AddMassTransit(bus =>
    bus.UsingRabbitMq((_, cfg) => cfg.ConfigureTransport(builder.Configuration)));
builder.Services.WaitForBus();
builder.Services.AddHostedService<OutboxPublisher>();
var app = builder.Build();
app.MapHealthChecks("/health");
app.MapGet("/definitions/{id:guid}", (Guid id, ReportStore store) => store.Read(id));
app.MapPut("/definitions/{id:guid}", (Guid id, EditDefinition edit, ReportStore store) => store.Edit(id, edit));
app.Run();
