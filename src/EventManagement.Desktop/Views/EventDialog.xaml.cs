using System.Globalization;
using System.Windows;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Desktop.Services;

namespace EventManagement.Desktop.Views;

public partial class EventDialog : Window
{
    public EventDialog()
    {
        InitializeComponent();
        DateBox.Text = DateTime.Now.AddDays(14).ToString("dd.MM.yyyy");
        CapacityBox.Text = "50";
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
        var request = new CreateEventRequest(TitleBox.Text, DescriptionBox.Text, new DateTimeOffset(local).ToUniversalTime(), LocationBox.Text, capacity);
        var saved = await Guard.RunAsync(async () =>
        {
            await using var db = Db.Open();
            await new EventService(db).CreateAsync(request, CancellationToken.None);
        });
        if (saved)
            DialogResult = true;
    }
}
