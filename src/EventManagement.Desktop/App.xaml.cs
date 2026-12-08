using System.Windows;
using EventManagement.Core.Data;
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
            await using var db = Db.Open();
            await DatabaseInitializer.InitializeAsync(db, CancellationToken.None, Db.StartupOptions);
            hasAccounts = await DatabaseInitializer.HasAccountsAsync(db, CancellationToken.None);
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

    public static void ShowLogin()
    {
        Session.Account = null;
        new LoginWindow().Show();
    }
}
