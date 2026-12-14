using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Events;

public sealed class EventService(EventManagementDbContext db) : IEventCapacityService
{
    public async Task<EventDto> CreateAsync(CreateEventRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Location))
            throw new DomainException("INVALID_EVENT", "Название и место обязательны.");
        if (request.TotalCapacity < 1)
            throw new DomainException("INVALID_EVENT", "Вместимость должна быть больше нуля.");
        if (request.StartDate <= DateTimeOffset.UtcNow)
            throw new DomainException("INVALID_EVENT", "Дата мероприятия должна быть в будущем.");
        ValidateFields(request.Title, request.Description, request.Location, request.TotalCapacity);
        var item = new EventRecord
        {
            Id = Guid.NewGuid(),
            Title = request.Title.Trim(),
            Description = request.Description?.Trim() ?? "",
            StartDate = request.StartDate.ToUniversalTime(),
            Location = request.Location.Trim(),
            TotalCapacity = request.TotalCapacity,
            AvailableSeats = request.TotalCapacity
        };
        db.Events.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(item);
    }

    public async Task<IReadOnlyList<EventDto>> ListAsync(CancellationToken cancellationToken)
    {
        var events = await db.Events.AsNoTracking().ToListAsync(cancellationToken);
        return events.OrderBy(item => item.StartDate).Select(ToDto).ToArray();
    }

    /// <summary>
    /// Блокирует строку мероприятия (SELECT ... FOR UPDATE) до конца текущей транзакции.
    /// Единый порядок блокировок во всех операциях: мероприятие -> регистрация -> билет.
    /// Это исключает взаимоблокировки и гонки между регистрацией, отменой регистрации,
    /// отменой мероприятия, редактированием и отметкой прохода.
    /// </summary>
    internal static Task<EventRecord?> LockEventAsync(EventManagementDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Events.FromSqlInterpolated($"SELECT * FROM \"Events\" WHERE \"Id\" = {id} FOR UPDATE")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Отмена мероприятия (только администратор). В одной транзакции: сначала блокируется запись мероприятия,
    /// затем статус мероприятия -> Cancelled, активные регистрации и неиспользованные билеты -> Cancelled.
    /// Регистрации с уже использованным билетом сохраняются как история фактического прохода.
    /// Конкурентная регистрация ждёт снятия блокировки и после неё получает EVENT_CANCELLED.
    /// </summary>
    public async Task CancelAsync(Guid id, AccountDto actor, CancellationToken cancellationToken)
    {
        Access.RequireAdmin(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var item = await LockEventAsync(db, id, cancellationToken)
                ?? throw new DomainException("EVENT_NOT_FOUND", "Мероприятие не найдено.");
            if (item.Status == "Cancelled")
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            await db.Events.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Cancelled"), cancellationToken);
            var registrationIds = db.Registrations.Where(r => r.EventId == id && r.Status == "Active").Select(r => r.Id);
            await db.Tickets.Where(t => t.Status == "Active" && registrationIds.Contains(t.RegistrationId))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, "Cancelled"), cancellationToken);
            var usedRegistrations = db.Tickets.Where(t => t.Status == "Used").Select(t => t.RegistrationId);
            await db.Registrations.Where(r => r.EventId == id && r.Status == "Active" && !usedRegistrations.Contains(r.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "Cancelled"), cancellationToken);
            var stillActive = await db.Registrations.CountAsync(r => r.EventId == id && r.Status == "Active", cancellationToken);
            await db.Events.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.AvailableSeats, x => x.TotalCapacity - stillActive), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>Редактирование: нельзя менять отменённые и уже начавшиеся мероприятия, вместимость не ниже числа занятых мест.</summary>
    public async Task<EventDto> UpdateAsync(Guid id, UpdateEventRequest request, AccountDto actor, CancellationToken cancellationToken)
    {
        Access.RequireStaff(actor);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Location))
            throw new DomainException("INVALID_EVENT", "Название и место обязательны.");
        if (request.TotalCapacity < 1)
            throw new DomainException("INVALID_EVENT", "Вместимость должна быть больше нуля.");
        ValidateFields(request.Title, request.Description, request.Location, request.TotalCapacity);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var item = await LockEventAsync(db, id, cancellationToken)
                ?? throw new DomainException("EVENT_NOT_FOUND", "Мероприятие не найдено.");
            if (item.Status == "Cancelled")
                throw new DomainException("EVENT_CANCELLED", "Отменённое мероприятие нельзя редактировать.");
            if (item.StartDate <= DateTimeOffset.UtcNow)
                throw new DomainException("EVENT_STARTED", "Прошедшее или начавшееся мероприятие нельзя редактировать.");
            if (request.StartDate <= DateTimeOffset.UtcNow)
                throw new DomainException("INVALID_EVENT", "Дата мероприятия должна быть в будущем.");
            var occupied = item.TotalCapacity - item.AvailableSeats;
            if (request.TotalCapacity < occupied)
                throw new DomainException("CAPACITY_BELOW_REGISTERED", $"Вместимость не может быть меньше числа занятых мест ({occupied}).");
            var title = request.Title.Trim();
            var description = request.Description?.Trim() ?? "";
            var location = request.Location.Trim();
            var seats = request.TotalCapacity - occupied;
            await db.Events.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Title, title)
                .SetProperty(x => x.Description, description)
                .SetProperty(x => x.StartDate, request.StartDate.ToUniversalTime())
                .SetProperty(x => x.Location, location)
                .SetProperty(x => x.TotalCapacity, request.TotalCapacity)
                .SetProperty(x => x.AvailableSeats, seats), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return new EventDto(id, title, description, request.StartDate.ToUniversalTime(), location, request.TotalCapacity, seats, item.Status);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private static void ValidateFields(string title, string? description, string location, int capacity)
    {
        if (title.Trim().Length > 200)
            throw new DomainException("INVALID_EVENT", "Название не длиннее 200 символов.");
        if ((description?.Trim().Length ?? 0) > 2000)
            throw new DomainException("INVALID_EVENT", "Описание не длиннее 2000 символов.");
        if (location.Trim().Length > 300)
            throw new DomainException("INVALID_EVENT", "Место не длиннее 300 символов.");
        if (capacity > 100000)
            throw new DomainException("INVALID_EVENT", "Вместимость не больше 100000.");
    }

    public async Task<EventDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new DomainException("EVENT_NOT_FOUND", "Мероприятие не найдено.");
        return ToDto(item);
    }

    public async Task<ReserveSpotResult> ReserveAsync(ReserveSpotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.EventId, cancellationToken);
        if (current is null)
            return new ReserveSpotResult(false, "EVENT_NOT_FOUND");
        if (current.Status != "Published")
            return new ReserveSpotResult(false, "EVENT_CANCELLED");
        if (current.StartDate <= DateTimeOffset.UtcNow)
            return new ReserveSpotResult(false, "EVENT_STARTED");
        var changed = await db.Events.Where(x => x.Id == request.EventId && x.Status == "Published" && x.AvailableSeats > 0 && x.StartDate > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.AvailableSeats, x => x.AvailableSeats - 1), cancellationToken);
        if (changed == 1)
            return new ReserveSpotResult(true, null);
        var item = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.EventId, cancellationToken);
        return new ReserveSpotResult(false, item is null ? "EVENT_NOT_FOUND" : item.Status != "Published" ? "EVENT_CANCELLED" : item.StartDate <= DateTimeOffset.UtcNow ? "EVENT_STARTED" : "EVENT_FULL");
    }

    public async Task ReleaseAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var changed = await db.Events.Where(x => x.Id == eventId && x.AvailableSeats < x.TotalCapacity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.AvailableSeats, x => x.AvailableSeats + 1), cancellationToken);
        if (changed != 1)
            throw new DomainException("CAPACITY_INVALID", "Невозможно вернуть место для этой регистрации.");
    }

    private static EventDto ToDto(EventRecord x) => new(x.Id, x.Title, x.Description, x.StartDate, x.Location, x.TotalCapacity, x.AvailableSeats, x.Status);
}
