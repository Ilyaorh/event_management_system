using System.IO;
using System.Text.Json;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Desktop.Services;

public static class Db
{
    private static string? connectionString;

    public static string ConnectionString
    {
        get
        {
            if (connectionString is not null)
                return connectionString;
            var fromEnvironment = Environment.GetEnvironmentVariable("EVENTS_DB");
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
                return connectionString = fromEnvironment;
            var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return connectionString = document.RootElement.GetProperty("ConnectionString").GetString() ?? "";
        }
    }

    public static EventManagementDbContext Open()
    {
        var options = new DbContextOptionsBuilder<EventManagementDbContext>().UseNpgsql(ConnectionString).Options;
        return new EventManagementDbContext(options);
    }
}
