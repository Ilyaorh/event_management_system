using System.Globalization;
using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class EventDialog : Window
{
    private readonly EventDto? existing;

    public EventDialog(EventDto? existing = null)
    {
        InitializeComponent();
        this.existing = existing;
        if (existing is null)
        {
            DateBox.Text = DateTime.Now.AddDays(14).ToString("dd.MM.yyyy");
            CapacityBox.Text = "50";
            return;
        }
        var local = existing.StartDate.ToLocalTime();
        Title = "Редактирование мероприятия";
        HeaderText.Text = "Редактирование";
        SaveButton.Content = "Сохранить";
        TitleBox.Text = existing.Title;
        DescriptionBox.Text = existing.Description;
        DateBox.Text = local.ToString("dd.MM.yyyy");
        TimeBox.Text = local.ToString("HH:mm");
        LocationBox.Text = existing.Location;
        CapacityBox.Text = existing.TotalCapacity.ToString();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var text = DateBox.Text.Trim() + " " + TimeBox.Text.Trim();
        if (!DateTime.TryParseExact(text, "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            MessageDialog.Show("Проверьте дату", "Дата и время должны быть в формате дд.мм.гггг и чч:мм.");
            return;
        }
        if (!int.TryParse(CapacityBox.Text, out var capacity))
        {
            MessageDialog.Show("Проверьте вместимость", "Вместимость должна быть целым числом.");
            return;
        }
        var start = new DateTimeOffset(local).ToUniversalTime();
        var saved = await Guard.RunAsync(async () =>
        {
            await using var w = Work.Open();
            if (existing is null)
                await w.Events.CreateAsync(new CreateEventRequest(TitleBox.Text, DescriptionBox.Text, start, LocationBox.Text, capacity), CancellationToken.None);
            else
                await w.Events.UpdateAsync(existing.Id, new UpdateEventRequest(TitleBox.Text, DescriptionBox.Text, start, LocationBox.Text, capacity), Session.Account!, CancellationToken.None);
        }, SaveButton);
        if (saved)
            DialogResult = true;
    }
}
