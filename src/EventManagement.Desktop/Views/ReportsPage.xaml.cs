using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Core.Reports;
using EventManagement.Desktop.Services;
using Microsoft.Win32;

namespace EventManagement.Desktop.Views;

public partial class ReportsPage : UserControl
{
    private bool ready;
    private IReadOnlyList<RegistrationRow> rows = [];

    public ReportsPage()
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
            rows = await new ReportService(db).RegistrationsAsync(eventId, CancellationToken.None);
        });
        Grid.ItemsSource = rows.Select(x => new
        {
            x.ParticipantName,
            x.EventTitle,
            Date = Texts.Date(x.RegisteredAt),
            Status = Texts.RegistrationStatus(x.Status),
            Code = x.TicketCode.Length > 12 ? x.TicketCode[..12] + "…" : x.TicketCode,
            Ticket = Texts.TicketStatus(x.TicketStatus)
        }).ToList();
        TotalValue.Text = rows.Count.ToString();
        ActiveValue.Text = rows.Count(x => x.Status == "Active").ToString();
        CancelledValue.Text = rows.Count(x => x.Status == "Cancelled").ToString();
        UsedValue.Text = rows.Count(x => x.TicketStatus == "Used").ToString();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (rows.Count == 0)
        {
            MessageDialog.Show("Нечего выгружать", "По выбранному мероприятию нет регистраций.");
            return;
        }
        var dialog = new SaveFileDialog
        {
            Filter = "Таблица CSV (*.csv)|*.csv",
            FileName = $"registrations_{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            File.WriteAllText(dialog.FileName, ReportService.ToCsv(rows), new UTF8Encoding(true));
            MessageDialog.Show("Отчёт сохранён", $"Записей в файле: {rows.Count}.");
        }
        catch (IOException error)
        {
            MessageDialog.Show("Не удалось сохранить файл", error.Message);
        }
    }
}
