using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Views;
using Npgsql;

namespace EventManagement.Desktop.Services;

public static class Guard
{
    public const string DatabaseUnavailable = "Не удаётся подключиться к базе данных PostgreSQL. Проверьте, что сервер запущен и параметры подключения верны, затем повторите действие.";
    public const string UnexpectedError = "Произошла непредвиденная ошибка. Подробности записаны в журнал приложения.";

    /// <summary>Тексты для пользователя: ошибки бизнес-логики показываются как есть, технические — обобщённо, с записью в журнал.</summary>
    public static string Describe(Exception error, out string title)
    {
        switch (error)
        {
            case DomainException domain:
                title = "Не удалось выполнить действие";
                return domain.Message;
            case NpgsqlException or System.Net.Sockets.SocketException or TimeoutException
                or Microsoft.EntityFrameworkCore.DbUpdateException { InnerException: NpgsqlException }:
                AppLog.Error(error, "database");
                title = "База данных недоступна";
                return DatabaseUnavailable;
            default:
                AppLog.Error(error, "unexpected");
                title = "Ошибка приложения";
                return UnexpectedError;
        }
    }

    /// <summary>Выполняет действие, показывает понятную ошибку; на время выполнения блокирует кнопку (защита от повторного нажатия).</summary>
    public static async Task<bool> RunAsync(Func<Task> action, Button? button = null)
    {
        if (button is not null)
        {
            if (!button.IsEnabled)
                return false;
            button.IsEnabled = false;
        }
        try
        {
            await action();
            return true;
        }
        catch (Exception error)
        {
            var text = Describe(error, out var title);
            MessageDialog.Show(title, text);
            return false;
        }
        finally
        {
            if (button is not null)
                button.IsEnabled = true;
        }
    }
}
