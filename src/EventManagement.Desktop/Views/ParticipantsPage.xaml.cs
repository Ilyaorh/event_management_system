using System.Windows;
using System.Windows.Controls;
using EventManagement.Core.Contracts;
using EventManagement.Core.Reports;
using EventManagement.Core.Users;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class ParticipantsPage : UserControl
{
    private List<ParticipantView> all = [];

    public ParticipantsPage()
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
            var participants = await w.Participants.ListAsync(CancellationToken.None);
            var rows = await w.Reports.RegistrationsAsync(null, CancellationToken.None);
            all = participants.Select(x => new ParticipantView(x.Name,
                rows.Count(r => r.ParticipantName == x.Name && r.Status == "Active"))).ToList();
            CountText.Text = $"Всего участников: {participants.Count}";
        });
        ApplySearch();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        ApplySearch();
    }

    private void ApplySearch()
    {
        var text = SearchBox.Text.Trim();
        Grid.ItemsSource = text.Length == 0
            ? all
            : all.Where(x => x.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var added = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            await w.Participants.CreateAsync(new CreateParticipantRequest(NameBox.Text), CancellationToken.None);
        }, sender as System.Windows.Controls.Button);
        if (!added)
            return;
        NameBox.Clear();
        await LoadAsync();
    }

    private sealed record ParticipantView(string Name, int Active);
}
