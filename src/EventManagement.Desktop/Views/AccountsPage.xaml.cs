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
            await using var w = Work.Open();
            var accounts = await w.Accounts.ListAsync(Session.Account!, CancellationToken.None);
            Grid.ItemsSource = accounts.Select(x => new AccountRow(x.Id, x.Login, x.DisplayName, x.Role == "Admin" ? "Администратор" : "Организатор", x.IsActive ? "Активна" : "Заблокирована", x.IsActive)).ToList();
        });
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var role = ((ComboBoxItem)RoleBox.SelectedItem).Tag?.ToString() ?? "Organizer";
        var added = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            await w.Accounts.CreateAsync(Session.Account!, LoginBox.Text, PasswordBox.Password, NameBox.Text, role, CancellationToken.None);
        }, AddButton);
        if (!added)
            return;
        LoginBox.Clear();
        NameBox.Clear();
        PasswordBox.Clear();
        await LoadAsync();
    }

    private AccountRow? Selected()
    {
        if (Grid.SelectedItem is AccountRow row)
            return row;
        MessageDialog.Show("Выберите сотрудника", "Отметьте учётную запись в списке.");
        return null;
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (Selected() is { } row)
            new PasswordDialog(row.Id, row.Login) { Owner = Window.GetWindow(this) }.ShowDialog();
        await Task.CompletedTask;
    }

    private async void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (Selected() is not { } row)
            return;
        var done = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            await w.Accounts.SetActiveAsync(Session.Account!, row.Id, !row.IsActive, CancellationToken.None);
        }, ToggleButton);
        if (done)
            await LoadAsync();
    }

    private sealed record AccountRow(Guid Id, string Login, string DisplayName, string RoleTitle, string StateTitle, bool IsActive);
}
