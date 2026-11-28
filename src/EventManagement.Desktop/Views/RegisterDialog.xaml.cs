using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using EventManagement.Desktop.Services;
using Microsoft.Extensions.Logging.Abstractions;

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
            await using var db = Db.Open();
            ParticipantBox.ItemsSource = await new ParticipantService(db).ListAsync(CancellationToken.None);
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
            await using var db = Db.Open();
            var service = new RegistrationService(db, new EventService(db), new TicketService(db), NullLogger<RegistrationService>.Instance);
            await service.CreateAsync(new CreateRegistrationRequest(participant.Id, eventId), CancellationToken.None);
        });
        if (saved)
            DialogResult = true;
    }
}
