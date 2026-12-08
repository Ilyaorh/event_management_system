using System.Windows;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

/// <summary>Смена собственного пароля (targetId = null) или сброс пароля сотрудника администратором.</summary>
public partial class PasswordDialog : Window
{
    private readonly Guid? targetId;

    public PasswordDialog(Guid? targetId = null, string? targetName = null)
    {
        InitializeComponent();
        this.targetId = targetId;
        HeaderText.Text = targetId is null ? "Смена пароля" : $"Сброс пароля: {targetName}";
        CurrentPanel.Visibility = targetId is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (NewBox.Password != RepeatBox.Password)
        {
            MessageDialog.Show("Пароли не совпадают", "Введите одинаковый новый пароль в оба поля.");
            return;
        }
        var saved = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            if (targetId is null)
                await w.Accounts.ChangeOwnPasswordAsync(Session.Account!, CurrentBox.Password, NewBox.Password, CancellationToken.None);
            else
                await w.Accounts.ResetPasswordAsync(Session.Account!, targetId.Value, NewBox.Password, CancellationToken.None);
        }, SaveButton);
        if (saved)
            DialogResult = true;
    }
}
