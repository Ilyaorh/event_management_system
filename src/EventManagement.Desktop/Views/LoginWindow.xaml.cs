using System.Windows;
using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoginBox.Focus();
    }

    private async void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        LoginButton.IsEnabled = false;
        try
        {
            await using var db = Db.Open();
            Session.Account = await new AccountService(db).LoginAsync(LoginBox.Text, PasswordBox.Password, CancellationToken.None);
            new MainWindow().Show();
            Close();
        }
        catch (DomainException error)
        {
            ErrorText.Text = error.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        catch (Exception error)
        {
            ErrorText.Text = "Ошибка базы данных: " + error.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            LoginButton.IsEnabled = true;
        }
    }
}
