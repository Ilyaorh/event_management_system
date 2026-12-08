using System.IO;
using System.Text.Json;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Desktop.Services;

/// <summary>
/// Параметры подключения не хранятся в коде и репозитории. Порядок источников:
/// 1) переменная EVENTS_DB (полная строка подключения);
/// 2) appsettings.local.json рядом с программой (не попадает в репозиторий);
/// 3) appsettings.json (без пароля).
/// Пароль можно передать отдельно переменной EVENTS_DB_PASSWORD.
/// </summary>
public static class Db
{
    private static string? connectionString;

    public static string ConnectionString
    {
        get
        {
            if (connectionString is not null)
                return connectionString;
            var value = Environment.GetEnvironmentVariable("EVENTS_DB");
            if (string.IsNullOrWhiteSpace(value))
                value = ReadSetting("appsettings.local.json") ?? ReadSetting("appsettings.json") ?? "";
            var password = Environment.GetEnvironmentVariable("EVENTS_DB_PASSWORD");
            if (!string.IsNullOrEmpty(password) && !value.Contains("Password=", StringComparison.OrdinalIgnoreCase))
                value = value.TrimEnd(';') + ";Password=" + password;
            return connectionString = value;
        }
    }

    public static Core.Data.DatabaseOptions StartupOptions => new(
        SeedDemoData: string.Equals(Environment.GetEnvironmentVariable("EVENTS_SEED_DEMO"), "true", StringComparison.OrdinalIgnoreCase),
        AdminLogin: Environment.GetEnvironmentVariable("EVENTS_ADMIN_LOGIN"),
        AdminPassword: Environment.GetEnvironmentVariable("EVENTS_ADMIN_PASSWORD"));

    private static string? ReadSetting(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path))
            return null;
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.TryGetProperty("ConnectionString", out var value) ? value.GetString() : null;
    }

    public static EventManagementDbContext Open()
    {
        var options = new DbContextOptionsBuilder<EventManagementDbContext>().UseNpgsql(ConnectionString).Options;
        return new EventManagementDbContext(options);
    }
}
