using System.Net.Http;
using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Views;

namespace EventManagement.Desktop.Services;

public static class Guard
{
    public const string ServerUnavailable = "Не удаётся подключиться к серверу приложения. Проверьте, что сервер запущен и адрес ApiUrl в appsettings.json указан верно, затем повторите действие.";
    public const string UnexpectedError = "Произошла непредвиденная ошибка. Подробности записаны в журнал приложения.";

    /// <summary>Тексты для пользователя: ошибки бизнес-логики (их присылает сервер) показываются как есть, технические — обобщённо, с записью в журнал.</summary>
    public static string Describe(Exception error, out string title)
    {
        switch (error)
        {
            case DomainException domain:
                title = "Не удалось выполнить действие";
                return domain.Message;
            case HttpRequestException or TaskCanceledException or System.Net.Sockets.SocketException or TimeoutException:
                AppLog.Error(error, "server");
                title = "Сервер недоступен";
                return ServerUnavailable;
            default:
                AppLog.Error(error, "unexpected");
                title = "Ошибка приложения";
                return UnexpectedError;
        }
    }

    /// <summary>
    /// Выполняет действие, показывает понятную ошибку; на время выполнения блокирует кнопку (защита от повторного нажатия).
    /// Если сервер сообщил, что сессия недействительна или сотрудник заблокирован, приложение возвращается к окну входа.
    /// </summary>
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
            if (error is DomainException { Code: "UNAUTHORIZED" or "ACCOUNT_BLOCKED" } && Session.Account is not null)
                App.ForceRelogin();
            return false;
        }
        finally
        {
            if (button is not null)
                button.IsEnabled = true;
        }
    }
}
