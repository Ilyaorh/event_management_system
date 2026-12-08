using System.Globalization;
using System.Windows.Data;

namespace EventManagement.Desktop.Services;

public static class Texts
{
    public static string EventStatus(string value, DateTimeOffset? start = null) =>
        value == "Cancelled" ? "Отменено" : start is { } at && at <= DateTimeOffset.UtcNow ? "Завершено" : "Открыто";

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
