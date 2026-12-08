using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EventManagement.Core.Data;

/// <summary>Используется только командой dotnet ef (создание миграций).</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<EventManagementDbContext>
{
    public EventManagementDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("EVENTS_DB") ?? "Host=localhost;Port=5432;Database=event_management;Username=event_app";
        var options = new DbContextOptionsBuilder<EventManagementDbContext>().UseNpgsql(connection).Options;
        return new EventManagementDbContext(options);
    }
}
