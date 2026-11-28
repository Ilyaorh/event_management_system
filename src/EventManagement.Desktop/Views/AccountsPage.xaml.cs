using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Accounts;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class AccountsPage : UserControl
{
    public AccountsPage()
    {
        InitializeComponent();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var accounts = await new AccountService(db).ListAsync(CancellationToken.None);
            Grid.ItemsSource = accounts.Select(x => new
            {
                x.Login,
                x.DisplayName,
                RoleTitle = x.Role == "Admin" ? "Администратор" : "Организатор"
            }).ToList();
        });
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var role = ((ComboBoxItem)RoleBox.SelectedItem).Tag?.ToString() ?? "Organizer";
        var added = await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            await new AccountService(db).CreateAsync(LoginBox.Text, PasswordBox.Password, NameBox.Text, role, CancellationToken.None);
        });
        if (!added)
            return;
        LoginBox.Clear();
        NameBox.Clear();
        PasswordBox.Clear();
        await LoadAsync();
    }
}
