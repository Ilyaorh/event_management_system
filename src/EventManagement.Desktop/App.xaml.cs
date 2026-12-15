using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Services;
using EventManagement.Desktop.Views;

namespace EventManagement.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool hasAccounts;
        try
        {
            // База данных создаётся и обновляется сервером; клиент только спрашивает, нужна ли первичная настройка.
            hasAccounts = (await Api.GetAsync<SetupStatus>("api/setup/status", CancellationToken.None)).HasAccounts;
        }
        catch (Exception error)
        {
            var text = Guard.Describe(error, out _);
            MessageBox.Show(text, "Не удалось запустить приложение", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        if (hasAccounts)
            ShowLogin();
        else
            new FirstRunWindow().Show();
    }

    /// <summary>Выход: сессия закрывается на сервере, на клиенте сбрасываются токен и сотрудник.</summary>
    public static void ShowLogin()
    {
        var token = Api.Token;
        Api.Token = null;
        Session.Account = null;
        if (!string.IsNullOrEmpty(token))
            _ = Api.LogoutAsync(token);
        new LoginWindow().Show();
    }

    /// <summary>Сессия больше не действует (например, сотрудника заблокировали): закрыть окна и открыть вход.</summary>
    public static void ForceRelogin()
    {
        var open = Current.Windows.Cast<Window>().ToList();
        ShowLogin();
        foreach (var window in open)
            window.Close();
    }
}
