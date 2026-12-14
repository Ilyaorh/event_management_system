using System.Security.Cryptography;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace EventManagement.Core.Tickets;

public sealed class TicketService(EventManagementDbContext db) : ITicketService
{
    public async Task<TicketDto> GenerateAsync(GenerateTicketRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var registration = await db.Registrations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.RegistrationId, cancellationToken);
        if (registration is null || registration.EventId != request.EventId || registration.UserId != request.UserId || registration.Status != "Active")
            throw new DomainException("REGISTRATION_NOT_FOUND", "Активная регистрация не найдена.");
        if (await db.Tickets.AnyAsync(x => x.RegistrationId == request.RegistrationId, cancellationToken))
            throw new DomainException("TICKET_ALREADY_GENERATED", "Билет для регистрации уже создан.");
        var ticket = new TicketRecord
        {
            Id = Guid.NewGuid(),
            RegistrationId = request.RegistrationId,
            UniqueCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(24))
        };
        db.Tickets.Add(ticket);
        return ToDto(ticket);
    }

    public async Task<TicketDto> GetAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == ticketId, cancellationToken)
            ?? throw new DomainException("TICKET_NOT_FOUND", "Билет не найден.");
        return ToDto(ticket);
    }

    /// <summary>Проход разрешён за 2 часа до начала и не позднее 12 часов после начала мероприятия.</summary>
    public static readonly TimeSpan CheckInOpensBefore = TimeSpan.FromHours(2);
    public static readonly TimeSpan CheckInClosesAfter = TimeSpan.FromHours(12);

    /// <summary>
    /// Отметка прохода. Выполняется в транзакции с блокировкой записи мероприятия (тот же порядок, что в отмене
    /// мероприятия, редактировании и отмене регистрации), поэтому правила проверяются по актуальным данным:
    /// одновременные отмена мероприятия, отмена регистрации или перенос времени не приводят к недопустимому проходу.
    /// </summary>
    public async Task CheckInAsync(string uniqueCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(uniqueCode))
            throw new DomainException("INVALID_TICKET", "Укажите код билета.");
        var code = uniqueCode.Trim();
        var eventId = await (from t in db.Tickets.AsNoTracking()
                             join r in db.Registrations.AsNoTracking() on t.RegistrationId equals r.Id
                             where t.UniqueCode == code
                             select (Guid?)r.EventId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("TICKET_NOT_FOUND", "Билет не найден.");

        var ownTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            await EventService.LockEventAsync(db, eventId, cancellationToken);
            var info = await (from t in db.Tickets.AsNoTracking()
                              join r in db.Registrations.AsNoTracking() on t.RegistrationId equals r.Id
                              join e in db.Events.AsNoTracking() on r.EventId equals e.Id
                              where t.UniqueCode == code
                              select new { t.Id, TicketStatus = t.Status, RegistrationStatus = r.Status, EventStatus = e.Status, e.StartDate })
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("TICKET_NOT_FOUND", "Билет не найден.");
            if (info.EventStatus == "Cancelled")
                throw new DomainException("EVENT_CANCELLED", "Мероприятие отменено, проход по билету невозможен.");
            if (info.RegistrationStatus != "Active")
                throw new DomainException("REGISTRATION_CANCELLED", "Регистрация отменена, проход по билету невозможен.");
            if (info.TicketStatus == "Used")
                throw new DomainException("TICKET_NOT_ACTIVE", "Билет уже использован.");
            if (info.TicketStatus != "Active")
                throw new DomainException("TICKET_NOT_ACTIVE", "Билет отменён.");
            var now = DateTimeOffset.UtcNow;
            if (now < info.StartDate - CheckInOpensBefore)
                throw new DomainException("CHECKIN_TOO_EARLY", "Проход ещё не открыт: он начинается за 2 часа до мероприятия.");
            if (now > info.StartDate + CheckInClosesAfter)
                throw new DomainException("CHECKIN_CLOSED", "Время прохода по билету истекло.");
            var changed = await db.Tickets.Where(x => x.Id == info.Id && x.Status == "Active")
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, "Used"), cancellationToken);
            if (changed != 1)
                throw new DomainException("TICKET_NOT_ACTIVE", "Билет уже использован или отменён.");
            if (ownTransaction is not null)
                await ownTransaction.CommitAsync(cancellationToken);
        }
        catch
        {
            if (ownTransaction is not null)
                await ownTransaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (ownTransaction is not null)
                await ownTransaction.DisposeAsync();
        }
    }

    private static TicketDto ToDto(TicketRecord ticket)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(ticket.UniqueCode, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(5);
        return new TicketDto(ticket.Id, ticket.RegistrationId, ticket.UniqueCode, png, ticket.Status);
    }
}
