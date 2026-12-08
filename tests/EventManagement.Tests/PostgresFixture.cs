using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Tests;

internal sealed class PostgresFixture : IDisposable
{
    // Параметры тестового сервера PostgreSQL берутся из переменной окружения TEST_DB_SERVER
    // (пример: "Host=localhost;Port=5432;Username=postgres;Password=...").
    private static readonly string Server = Environment.GetEnvironmentVariable("TEST_DB_SERVER") ?? "Host=localhost;Port=5432;Username=postgres";
    private readonly string name = $"event_test_{Guid.NewGuid():N}";

    public PostgresFixture()
    {
        using var db = Open();
        db.Database.Migrate();
    }

    public EventManagementDbContext Open()
    {
        var options = new DbContextOptionsBuilder<EventManagementDbContext>()
            .UseNpgsql($"{Server};Database={name};Timeout=5").Options;
        return new EventManagementDbContext(options);
    }

    public void Dispose()
    {
        using var db = Open();
        db.Database.EnsureDeleted();
    }
}
