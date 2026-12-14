using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Events;
using EventManagement.Core.Reports;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class DashboardPage : UserControl
{
    public DashboardPage()
    {
        InitializeComponent();
        PageTitle.Text = "Сегодня, " + DateTime.Now.ToString("d MMMM", CultureInfo.GetCultureInfo("ru-RU"));
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            var stats = await w.Reports.StatisticsAsync(CancellationToken.None);
            var events = await w.Events.ListAsync(CancellationToken.None);
            var rows = await w.Reports.RegistrationsAsync(null, CancellationToken.None);
            var now = DateTimeOffset.UtcNow;
            // Те же условия отбора, что и в ReportService.StatisticsAsync: опубликованные и ещё не начавшиеся мероприятия.
            var open = events.Where(x => ReportService.IsOpenEvent(x.Status, x.StartDate, now)).ToList();
            EventsValue.Text = stats.Events.ToString();
            ParticipantsValue.Text = stats.Participants.ToString();
            ActiveValue.Text = stats.ActiveRegistrations.ToString();
            CheckedValue.Text = stats.CheckedIn.ToString();
            SeatsText.Text = $"Занято {stats.TotalSeats - stats.FreeSeats} из {stats.TotalSeats} мест";
            OccupancyList.ItemsSource = open.Select(x => new
            {
                x.Title,
                Seats = $"{x.TotalCapacity - x.AvailableSeats} из {x.TotalCapacity}",
                Ratio = x.TotalCapacity > 0 ? (double)(x.TotalCapacity - x.AvailableSeats) / x.TotalCapacity : 0
            }).ToList();
            RecentList.ItemsSource = rows.Where(x => x.Status == "Active" && x.TicketStatus != "Cancelled").Take(6).ToList();
        });
    }
}
