using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class FirstRunWindow : Window
{
    public FirstRunWindow() => InitializeComponent();

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        if (PasswordBox.Password != RepeatBox.Password)
        {
            MessageDialog.Show("Пароли не совпадают", "Введите одинаковый пароль в оба поля.");
            return;
        }
        var saved = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            await w.Accounts.CreateAsync(LoginBox.Text, PasswordBox.Password, NameBox.Text, Access.Admin, CancellationToken.None);
        }, CreateButton);
        if (!saved)
            return;
        App.ShowLogin();
        Close();
    }
}
