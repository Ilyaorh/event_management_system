using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class EventsPage : UserControl
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public EventsPage()
    {
        InitializeComponent();
        CancelEventButton.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            var events = await new EventService(db).ListAsync(CancellationToken.None);
            EventList.ItemsSource = events.Select(x =>
            {
                var local = x.StartDate.ToLocalTime();
                return new EventRow(x.Id, x.StartDate, local.ToString("dd"), local.ToString("MMM, HH:mm", Ru), x.Title, x.Location,
                    $"{x.TotalCapacity - x.AvailableSeats} / {x.TotalCapacity}", Texts.EventStatus(x.Status), x.Status);
            }).ToList();
            CountText.Text = $"Всего мероприятий: {events.Count}";
        });
    }

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new EventDialog { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        if (EventList.SelectedItem is not EventRow row)
        {
            MessageDialog.Show("Выберите мероприятие", "Отметьте мероприятие в списке, затем нажмите «Записать участника».");
            return;
        }
        var dialog = new RegisterDialog(row.Id, row.Title) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }

    private async void CancelEvent_Click(object sender, RoutedEventArgs e)
    {
        if (EventList.SelectedItem is not EventRow row)
        {
            MessageDialog.Show("Выберите мероприятие", "Отметьте мероприятие в списке, которое нужно отменить.");
            return;
        }
        if (!MessageDialog.Confirm("Отменить мероприятие", $"Мероприятие «{row.Title}» будет отменено, новые регистрации закроются."))
            return;
        await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            await new EventService(db).CancelAsync(row.Id, CancellationToken.None);
        });
        await LoadAsync();
    }

    private sealed record EventRow(Guid Id, DateTimeOffset Start, string Day, string MonthTime, string Title, string Location, string Seats, string Status, string RawStatus);
}
