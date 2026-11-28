using System.Windows;

namespace EventManagement.Desktop.Views;

public partial class MessageDialog : Window
{
    private MessageDialog(string title, string body, bool confirm)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        BodyText.Text = body;
        CancelButton.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        OkButton.Content = confirm ? "Подтвердить" : "Понятно";
    }

    public static void Show(string title, string body)
    {
        new MessageDialog(title, body, false) { Owner = Application.Current.MainWindow }.ShowDialog();
    }

    public static bool Confirm(string title, string body)
    {
        return new MessageDialog(title, body, true) { Owner = Application.Current.MainWindow }.ShowDialog() == true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
