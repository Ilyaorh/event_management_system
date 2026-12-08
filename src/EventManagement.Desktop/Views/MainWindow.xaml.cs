using System.Windows;
using System.Windows.Controls;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Application.Current.MainWindow = this;
        UserName.Text = Session.Account?.DisplayName;
        UserRole.Text = Session.RoleTitle;
        NavAccounts.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        NavDashboard.IsChecked = true;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (Host is null || sender is not RadioButton button)
            return;
        Host.Content = button.Tag?.ToString() switch
        {
            "events" => new EventsPage(),
            "participants" => new ParticipantsPage(),
            "registrations" => new RegistrationsPage(),
            "checkin" => new CheckInPage(),
            "reports" => new ReportsPage(),
            "accounts" => new AccountsPage(),
            _ => new DashboardPage()
        };
    }

    private void Password_Click(object sender, RoutedEventArgs e)
    {
        if (new PasswordDialog { Owner = this }.ShowDialog() == true)
            MessageDialog.Show("Пароль изменён", "Новый пароль сохранён. При следующем входе используйте его.");
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        App.ShowLogin();
        Close();
    }
}
