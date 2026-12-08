using System.IO;

namespace EventManagement.Desktop.Services;

/// <summary>Журнал технических ошибок: %LOCALAPPDATA%\EventManagement\logs\app-YYYYMMDD.log</summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static string Directory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EventManagement", "logs");

    public static void Error(Exception error, string context)
    {
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.AppendAllText(Path.Combine(Directory, $"app-{DateTime.Now:yyyyMMdd}.log"),
                    $"{DateTime.Now:O} [{context}] {error}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
