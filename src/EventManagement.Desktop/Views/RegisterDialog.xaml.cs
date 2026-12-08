using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class RegisterDialog : Window
{
    private readonly Guid eventId;

    public RegisterDialog(Guid eventId, string title)
    {
        InitializeComponent();
        this.eventId = eventId;
        EventText.Text = title;
    }

    private async void Dialog_Loaded(object sender, RoutedEventArgs e)
    {
        await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            ParticipantBox.ItemsSource = await w.Participants.ListAsync(CancellationToken.None);
        });
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (ParticipantBox.SelectedItem is not ParticipantDto participant)
        {
            MessageDialog.Show("Выберите участника", "Выберите участника из списка.");
            return;
        }
        var saved = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            var service = w.Registrations;
            await service.CreateAsync(new CreateRegistrationRequest(participant.Id, eventId), CancellationToken.None);
        }, sender as System.Windows.Controls.Button);
        if (saved)
            DialogResult = true;
    }
}
