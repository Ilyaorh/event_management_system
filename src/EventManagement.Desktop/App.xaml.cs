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
        try
        {
            await using var db = Db.Open();
            await DatabaseInitializer.InitializeAsync(db, CancellationToken.None);
        }
        catch (Exception error)
        {
            MessageBox.Show("Не удалось подключиться к базе данных PostgreSQL.\n" + error.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        ShowLogin();
    }

    public static void ShowLogin()
    {
        Session.Account = null;
        new LoginWindow().Show();
    }
}
