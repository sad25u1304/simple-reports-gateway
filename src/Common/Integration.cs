using MassTransit;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SimpleReports.Contracts;

public sealed record ReportDefinitionChangedV1(
    Guid EventId, Guid ReportId, DateTimeOffset ChangedAtUtc,
    int Revision, string Title, string Author)
{
    public const string Exchange = "reports.definition-changed.v1";
    public string Name => "ReportDefinitionChanged";
    public int Version => 1;
}

public static class Integration
{
    public static void ConfigureTransport(this IRabbitMqBusFactoryConfigurator cfg, IConfiguration settings)
    {
        cfg.Host(settings["Broker:Host"] ?? "rabbitmq", "/", host =>
        {
            host.Username(settings["Broker:User"] ?? throw new InvalidOperationException("Broker:User missing"));
            host.Password(settings["Broker:Password"] ?? throw new InvalidOperationException("Broker:Password missing"));
        });
        cfg.Message<ReportDefinitionChangedV1>(m => m.SetEntityName(ReportDefinitionChangedV1.Exchange));
    }

    public static void WaitForBus(this IServiceCollection services) =>
        services.Configure<MassTransitHostOptions>(o => o.WaitUntilStarted = true);
}

public sealed class Database(string path)
{
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, DefaultTimeout = 3
        }.ToString());
        connection.Open();
        return connection;
    }

    public void Initialize(string script)
    {
        using var connection = Open();
        using var command = connection.Command("PRAGMA journal_mode=WAL;");
        command.ExecuteScalar();
        command.CommandText = script;
        command.ExecuteNonQuery();
    }
}

public static class Sql
{
    public static SqliteCommand Command(this SqliteConnection connection, string sql,
        SqliteTransaction? transaction = null, params (string Key, object Value)[] parameters)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = transaction;
        foreach (var (key, value) in parameters)
            cmd.Parameters.AddWithValue(key, value);
        return cmd;
    }
}
