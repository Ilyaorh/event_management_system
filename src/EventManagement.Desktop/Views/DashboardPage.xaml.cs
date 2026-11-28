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
            await using var db = Db.Open();
            var stats = await new ReportService(db).StatisticsAsync(CancellationToken.None);
            var events = await new EventService(db).ListAsync(CancellationToken.None);
            var rows = await new ReportService(db).RegistrationsAsync(null, CancellationToken.None);
            EventsValue.Text = stats.Events.ToString();
            ParticipantsValue.Text = stats.Participants.ToString();
            ActiveValue.Text = stats.ActiveRegistrations.ToString();
            CheckedValue.Text = stats.CheckedIn.ToString();
            SeatsText.Text = $"Занято {stats.TotalSeats - stats.FreeSeats} из {stats.TotalSeats} мест";
            OccupancyList.ItemsSource = events.Where(x => x.Status == "Published").Select(x => new
            {
                x.Title,
                Seats = $"{x.TotalCapacity - x.AvailableSeats} из {x.TotalCapacity}",
                Ratio = (double)(x.TotalCapacity - x.AvailableSeats) / x.TotalCapacity
            }).ToList();
            RecentList.ItemsSource = rows.Where(x => x.Status == "Active").Take(6).ToList();
        });
    }
}
