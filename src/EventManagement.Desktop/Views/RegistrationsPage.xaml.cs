using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Reports;
using EventManagement.Core.Tickets;
using EventManagement.Desktop.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventManagement.Desktop.Views;

public partial class RegistrationsPage : UserControl
{
    private bool ready;

    public RegistrationsPage()
    {
        InitializeComponent();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var events = (await new EventService(db).ListAsync(CancellationToken.None)).ToList();
            events.Insert(0, new EventDto(Guid.Empty, "Все мероприятия", "", DateTimeOffset.UtcNow, "", 0, 0, ""));
            EventFilter.ItemsSource = events;
            EventFilter.SelectedIndex = 0;
        });
        ready = true;
        await LoadAsync();
    }

    private async void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ready)
            await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var filter = EventFilter.SelectedItem as EventDto;
        Guid? eventId = filter is null || filter.Id == Guid.Empty ? null : filter.Id;
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var rows = await new ReportService(db).RegistrationsAsync(eventId, CancellationToken.None);
            Grid.ItemsSource = rows.Select(x => new RegistrationView(x, x.ParticipantName, x.EventTitle, Texts.Date(x.RegisteredAt),
                Texts.RegistrationStatus(x.Status), Texts.TicketStatus(x.TicketStatus))).ToList();
            CountText.Text = $"Записей: {rows.Count}";
        });
    }

    private async void Ticket_Click(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is not RegistrationView row)
        {
            MessageDialog.Show("Выберите регистрацию", "Отметьте строку в таблице, чтобы открыть билет.");
            return;
        }
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var ticket = await new TicketService(db).GetAsync(row.Source.TicketId, CancellationToken.None);
            new TicketWindow(ticket, row.ParticipantName, row.EventTitle) { Owner = Window.GetWindow(this) }.ShowDialog();
        });
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is not RegistrationView row)
        {
            MessageDialog.Show("Выберите регистрацию", "Отметьте строку в таблице, которую нужно отменить.");
            return;
        }
        if (!MessageDialog.Confirm("Отменить регистрацию", $"Участник {row.ParticipantName} освободит место на мероприятии."))
            return;
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var service = new RegistrationService(db, new EventService(db), new TicketService(db), NullLogger<RegistrationService>.Instance);
            await service.CancelAsync(row.Source.RegistrationId, CancellationToken.None);
        });
        await LoadAsync();
    }

    private sealed record RegistrationView(RegistrationRow Source, string ParticipantName, string EventTitle, string Date, string Status, string Ticket);
}
