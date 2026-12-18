using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace OrderManagement.Tests;

public sealed class OrdersFactory : WebApplicationFactory<Program>
{
    // Каждый тест получает свою схему. Рабочие таблицы остаются нетронутыми.
    private readonly string server = Environment.GetEnvironmentVariable("ORDERS_TEST_DB")
        ?? throw new InvalidOperationException("Задайте ORDERS_TEST_DB для проверки PostgreSQL");
    private readonly string schema = "test_" + Guid.NewGuid().ToString("N");

    public string Key { get; } = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public string Connection => new NpgsqlConnectionStringBuilder(server)
    {
        SearchPath = schema, Pooling = false
    }.ToString();

    public OrdersFactory()
    {
        Execute(server, $"CREATE SCHEMA {schema}");
        var script = Path.Combine(AppContext.BaseDirectory, "db", "02_schema.sql");
        Execute(Connection, File.ReadAllText(script));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Orders", Connection);
        builder.UseSetting("JwtKey", Key);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            Execute(server, $"DROP SCHEMA IF EXISTS {schema} CASCADE");
    }

    private static void Execute(string connection, string sql)
    {
        using var db = new NpgsqlConnection(connection);
        db.Open();
        using var command = new NpgsqlCommand(sql, db);
        command.ExecuteNonQuery();
    }
}
