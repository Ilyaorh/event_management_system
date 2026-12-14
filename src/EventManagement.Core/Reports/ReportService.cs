using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Reports;

public sealed class ReportService(EventManagementDbContext db)
{
    /// <summary>
    /// Единое условие «открытого» мероприятия для статистики и пользовательского интерфейса:
    /// мероприятие опубликовано и ещё не началось (регистрация возможна).
    /// </summary>
    public static bool IsOpenEvent(string status, DateTimeOffset startDate, DateTimeOffset now) =>
        status == "Published" && startDate > now;

    public async Task<IReadOnlyList<RegistrationRow>> RegistrationsAsync(Guid? eventId, CancellationToken cancellationToken)
    {
        var query = from r in db.Registrations.AsNoTracking()
                    join e in db.Events.AsNoTracking() on r.EventId equals e.Id
                    join p in db.Participants.AsNoTracking() on r.UserId equals p.Id
                    join t in db.Tickets.AsNoTracking() on r.Id equals t.RegistrationId
                    where eventId == null || r.EventId == eventId
                    select new RegistrationRow(r.Id, e.Id, e.Title, p.Name, r.RegisteredAt, r.Status, t.Id, t.UniqueCode, t.Status);
        var rows = await query.ToListAsync(cancellationToken);
        return rows.OrderByDescending(x => x.RegisteredAt).ToArray();
    }

    public async Task<StatisticsDto> StatisticsAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        // Условие совпадает с IsOpenEvent (выражение записано явно, чтобы выполняться на стороне PostgreSQL).
        var events = await db.Events.AsNoTracking().Where(x => x.Status == "Published" && x.StartDate > now).ToListAsync(cancellationToken);
        var participants = await db.Participants.CountAsync(cancellationToken);
        var active = await db.Registrations.CountAsync(x => x.Status == "Active", cancellationToken);
        var cancelled = await db.Registrations.CountAsync(x => x.Status == "Cancelled", cancellationToken);
        var used = await db.Tickets.CountAsync(x => x.Status == "Used", cancellationToken);
        return new StatisticsDto(events.Count, participants, active, used, cancelled,
            events.Sum(x => x.TotalCapacity), events.Sum(x => x.AvailableSeats));
    }

    public static string ToCsv(IEnumerable<RegistrationRow> rows)
    {
        var text = new StringBuilder();
        text.AppendLine("Участник;Мероприятие;Дата записи;Регистрация;Код билета;Билет");
        foreach (var row in rows)
        {
            text.AppendLine(string.Join(';',
                Cell(row.ParticipantName),
                Cell(row.EventTitle),
                row.RegisteredAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
                row.Status == "Cancelled" ? "Отменена" : "Активна",
                Cell(row.TicketCode),
                row.TicketStatus switch { "Used" => "Использован", "Cancelled" => "Отменён", _ => "Действует" }));
        }
        return text.ToString();
    }

    /// <summary>Экранирует разделители и нейтрализует формулы (=, +, -, @, табуляция, возврат каретки).</summary>
    public static string Cell(string value)
    {
        value ??= "";
        if (value.Length > 0 && (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r'))
            value = "'" + value;
        if (value.IndexOfAny([';', '"', '\n', '\r']) < 0)
            return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
