using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Reports;
using EventManagement.Core.Tickets;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class CheckInPage : UserControl
{
    public CheckInPage()
    {
        InitializeComponent();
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
            var rows = await new ReportService(db).RegistrationsAsync(null, CancellationToken.None);
            Grid.ItemsSource = rows.Where(x => x.Status == "Active" && x.TicketStatus == "Active")
                .Select(x => new TicketView(x.ParticipantName, x.EventTitle, x.TicketCode)).ToList();
        });
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Grid.SelectedItem is TicketView view)
            CodeBox.Text = view.Code;
    }

    private async void CheckIn_Click(object sender, RoutedEventArgs e)
    {
        ResultText.Text = "";
        var done = await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            await new TicketService(db).CheckInAsync(CodeBox.Text.Trim(), CancellationToken.None);
        });
        if (!done)
            return;
        ResultText.Foreground = (System.Windows.Media.Brush)FindResource("PositiveBrush");
        ResultText.Text = "Проход отмечен, билет использован";
        CodeBox.Clear();
        await LoadAsync();
    }

    private sealed record TicketView(string Name, string Event, string Code);
}
