using EventManagement.Core.Accounts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Reports;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventManagement.Desktop.Services;

/// <summary>Единица работы: один контекст БД и набор сервисов на одну операцию. Заменяет дублирование создания сервисов в окнах.</summary>
public sealed class Work : IAsyncDisposable
{
    private readonly EventManagementDbContext db;

    private Work(EventManagementDbContext db)
    {
        this.db = db;
        Events = new EventService(db);
        Tickets = new TicketService(db);
        Participants = new ParticipantService(db);
        Accounts = new AccountService(db);
        Reports = new ReportService(db);
        Registrations = new RegistrationService(db, Events, Tickets, NullLogger<RegistrationService>.Instance);
    }

    public EventService Events { get; }
    public TicketService Tickets { get; }
    public ParticipantService Participants { get; }
    public AccountService Accounts { get; }
    public ReportService Reports { get; }
    public RegistrationService Registrations { get; }

    public static Work Open() => new(Db.Open());

    public ValueTask DisposeAsync() => db.DisposeAsync();
}
