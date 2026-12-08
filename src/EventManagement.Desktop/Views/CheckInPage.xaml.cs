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
            await using var w = Work.Open();
            var rows = await w.Reports.RegistrationsAsync(null, CancellationToken.None);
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
            await using var w = Work.Open();
            await w.Tickets.CheckInAsync(CodeBox.Text.Trim(), CancellationToken.None);
        }, sender as System.Windows.Controls.Button);
        if (!done)
            return;
        ResultText.Foreground = (System.Windows.Media.Brush)FindResource("PositiveBrush");
        ResultText.Text = "Проход отмечен, билет использован";
        CodeBox.Clear();
        await LoadAsync();
    }

    private sealed record TicketView(string Name, string Event, string Code);
}
