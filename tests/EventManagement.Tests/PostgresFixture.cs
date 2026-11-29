using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Tests;

internal sealed class PostgresFixture : IDisposable
{
    private const string Server = "Host=localhost;Port=5432;Username=postgres";
    private readonly string name = $"event_test_{Guid.NewGuid():N}";

    public PostgresFixture()
    {
        using var db = Open();
        db.Database.EnsureCreated();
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
