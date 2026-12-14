using System.Globalization;
using System.Windows.Data;
using EventManagement.Core.Tickets;

namespace EventManagement.Desktop.Services;

public static class Texts
{
    /// <summary>
    /// Статус мероприятия для отображения: «Открыто» до начала, «Идёт» с момента начала до закрытия прохода
    /// (TicketService.CheckInClosesAfter), «Завершено» после закрытия прохода, «Отменено» для отменённых.
    /// </summary>
    public static string EventStatus(string value, DateTimeOffset? start = null)
    {
        if (value == "Cancelled")
            return "Отменено";
        if (start is not { } at)
            return "Открыто";
        var now = DateTimeOffset.UtcNow;
        if (now < at)
            return "Открыто";
        return now <= at + TicketService.CheckInClosesAfter ? "Идёт" : "Завершено";
    }

    public static string RegistrationStatus(string value) => value == "Cancelled" ? "Отменена" : "Активна";

    public static string TicketStatus(string value) => value switch
    {
        "Used" => "Использован",
        "Cancelled" => "Отменён",
        _ => "Действует"
    };

    public static string Date(DateTimeOffset value) => value.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
}

public sealed class StatusBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = value?.ToString() ?? "";
        var key = text is "Отменено" or "Отменена" or "Отменён" ? "NegativeBrush" : text is "Использован" or "Завершено" ? "MutedBrush" : "PositiveBrush";
        return System.Windows.Application.Current.FindResource(key);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
