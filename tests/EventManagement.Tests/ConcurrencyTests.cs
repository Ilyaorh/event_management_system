using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManagement.Tests;

/// <summary>
/// Интеграционные тесты конкурентных операций. Каждая операция выполняется в отдельном контексте
/// базы данных (отдельное подключение к PostgreSQL), итоговое состояние проверяется новым контекстом.
/// </summary>
public class ConcurrencyTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly AccountDto Admin = new(Guid.NewGuid(), "admin", "Админ", "Admin");

    private static RegistrationService Regs(EventManagementDbContext db) =>
        new(db, new EventService(db), new TicketService(db), NullLogger<RegistrationService>.Instance);

    /// <summary>Выполняет операцию в собственном контексте: null при успехе, иначе код ошибки бизнес-логики.</summary>
    private static async Task<string?> Run(PostgresFixture f, Func<EventManagementDbContext, Task> action)
    {
        await using var db = f.Open();
        try
        {
            await action(db);
            return null;
        }
        catch (DomainException ex)
        {
            return ex.Code;
        }
    }

    private static async Task<EventDto> CreateEvent(PostgresFixture f, int capacity, DateTimeOffset? start = null)
    {
        await using var db = f.Open();
        var ev = await new EventService(db).CreateAsync(new CreateEventRequest("Конкурентное", "", DateTimeOffset.UtcNow.AddDays(3), "Зал", capacity), Ct);
        if (start is { } at)
            await db.Events.Where(x => x.Id == ev.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.StartDate, at), Ct);
        return ev;
    }

    private static async Task<List<ParticipantDto>> CreateParticipants(PostgresFixture f, int count)
    {
        await using var db = f.Open();
        var service = new ParticipantService(db);
        var result = new List<ParticipantDto>();
        for (var i = 0; i < count; i++)
            result.Add(await service.CreateAsync(new CreateParticipantRequest($"Участник {i + 1}"), Ct));
        return result;
    }

    private static async Task<RegistrationWithTicket> Register(PostgresFixture f, Guid userId, Guid eventId)
    {
        await using var db = f.Open();
        return await Regs(db).CreateAsync(new CreateRegistrationRequest(userId, eventId), Ct);
    }

    private static async Task AssertSeatsConsistent(PostgresFixture f, Guid eventId)
    {
        await using var db = f.Open();
        var ev = await db.Events.AsNoTracking().SingleAsync(x => x.Id == eventId, Ct);
        var active = await db.Registrations.CountAsync(x => x.EventId == eventId && x.Status == "Active", Ct);
        Assert.Equal(ev.TotalCapacity - active, ev.AvailableSeats);
    }

    [Fact]
    public async Task CancelEvent_WithConcurrentRegistrations_LeavesNoActiveTickets()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 50);
        var users = await CreateParticipants(f, 10);
        await Register(f, users[0].Id, ev.Id);
        var tasks = users.Skip(1)
            .Select(u => Run(f, db => Regs(db).CreateAsync(new CreateRegistrationRequest(u.Id, ev.Id), Ct)))
            .Append(Run(f, db => new EventService(db).CancelAsync(ev.Id, Admin, Ct)))
            .ToList();
        var results = await Task.WhenAll(tasks);
        Assert.Null(results[^1]);
        Assert.All(results.Take(results.Length - 1), code => Assert.True(code is null or "EVENT_CANCELLED", code));
        await using var check = f.Open();
        Assert.Equal("Cancelled", (await check.Events.AsNoTracking().SingleAsync(x => x.Id == ev.Id, Ct)).Status);
        var activeTickets = await (from t in check.Tickets.AsNoTracking()
                                   join r in check.Registrations.AsNoTracking() on t.RegistrationId equals r.Id
                                   where r.EventId == ev.Id && t.Status == "Active"
                                   select t.Id).CountAsync(Ct);
        Assert.Equal(0, activeTickets);
        Assert.Equal(0, await check.Registrations.CountAsync(x => x.EventId == ev.Id && x.Status == "Active", Ct));
        await AssertSeatsConsistent(f, ev.Id);
    }

    [Fact]
    public async Task SameParticipant_RegisteredConcurrently_GetsSingleActiveRegistration()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 10);
        var user = (await CreateParticipants(f, 1))[0];
        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Run(f, db => Regs(db).CreateAsync(new CreateRegistrationRequest(user.Id, ev.Id), Ct))));
        Assert.Single(results, code => code is null);
        Assert.All(results.Where(code => code is not null), code => Assert.Equal("DUPLICATE_REGISTRATION", code));
        await using var check = f.Open();
        Assert.Equal(1, await check.Registrations.CountAsync(x => x.EventId == ev.Id && x.Status == "Active", Ct));
        Assert.Equal(9, (await check.Events.AsNoTracking().SingleAsync(x => x.Id == ev.Id, Ct)).AvailableSeats);
    }

    [Fact]
    public async Task ConcurrentRegistrations_NeverExceedCapacity()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 3);
        var users = await CreateParticipants(f, 10);
        var results = await Task.WhenAll(users
            .Select(u => Run(f, db => Regs(db).CreateAsync(new CreateRegistrationRequest(u.Id, ev.Id), Ct))));
        Assert.Equal(3, results.Count(code => code is null));
        Assert.All(results.Where(code => code is not null), code => Assert.Equal("EVENT_FULL", code));
        await using var check = f.Open();
        Assert.Equal(0, (await check.Events.AsNoTracking().SingleAsync(x => x.Id == ev.Id, Ct)).AvailableSeats);
        await AssertSeatsConsistent(f, ev.Id);
    }

    [Fact]
    public async Task CancelEvent_AndCheckIn_Concurrently_KeepConsistentState()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 5, DateTimeOffset.UtcNow.AddHours(1));
        var user = (await CreateParticipants(f, 1))[0];
        var reg = await Register(f, user.Id, ev.Id);
        var results = await Task.WhenAll(
            Run(f, db => new EventService(db).CancelAsync(ev.Id, Admin, Ct)),
            Run(f, db => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct)));
        Assert.Null(results[0]);
        Assert.True(results[1] is null or "EVENT_CANCELLED", results[1]);
        await using var check = f.Open();
        var ticket = await check.Tickets.AsNoTracking().SingleAsync(x => x.Id == reg.Ticket.Id, Ct);
        var registration = await check.Registrations.AsNoTracking().SingleAsync(x => x.Id == reg.Registration.Id, Ct);
        if (results[1] is null)
        {
            Assert.Equal("Used", ticket.Status);
            Assert.Equal("Active", registration.Status);
        }
        else
        {
            Assert.Equal("Cancelled", ticket.Status);
            Assert.Equal("Cancelled", registration.Status);
        }
        await AssertSeatsConsistent(f, ev.Id);
    }

    [Fact]
    public async Task CancelRegistration_AndCheckIn_Concurrently_OnlyOneSucceeds()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 5, DateTimeOffset.UtcNow.AddHours(1));
        var user = (await CreateParticipants(f, 1))[0];
        var reg = await Register(f, user.Id, ev.Id);
        var results = await Task.WhenAll(
            Run(f, db => Regs(db).CancelAsync(reg.Registration.Id, Ct)),
            Run(f, db => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct)));
        Assert.Single(results, code => code is null);
        await using var check = f.Open();
        var ticket = await check.Tickets.AsNoTracking().SingleAsync(x => x.Id == reg.Ticket.Id, Ct);
        var registration = await check.Registrations.AsNoTracking().SingleAsync(x => x.Id == reg.Registration.Id, Ct);
        if (results[0] is null)
        {
            Assert.Contains(results[1], new[] { "REGISTRATION_CANCELLED", "TICKET_NOT_ACTIVE" });
            Assert.Equal("Cancelled", ticket.Status);
            Assert.Equal("Cancelled", registration.Status);
        }
        else
        {
            Assert.Equal("ALREADY_CHECKED_IN", results[0]);
            Assert.Equal("Used", ticket.Status);
            Assert.Equal("Active", registration.Status);
        }
        await AssertSeatsConsistent(f, ev.Id);
    }

    [Fact]
    public async Task UpdateStartTime_AndCheckIn_Concurrently_RespectCurrentRules()
    {
        using var f = new PostgresFixture();
        var ev = await CreateEvent(f, 5, DateTimeOffset.UtcNow.AddHours(1));
        var user = (await CreateParticipants(f, 1))[0];
        var reg = await Register(f, user.Id, ev.Id);
        var organizer = new AccountDto(Guid.NewGuid(), "org", "Орг", "Organizer");
        var request = new UpdateEventRequest("Конкурентное", "", DateTimeOffset.UtcNow.AddDays(5), "Зал", 5);
        var results = await Task.WhenAll(
            Run(f, db => new EventService(db).UpdateAsync(ev.Id, request, organizer, Ct)),
            Run(f, db => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct)));
        Assert.Null(results[0]);
        await using var check = f.Open();
        var ticket = await check.Tickets.AsNoTracking().SingleAsync(x => x.Id == reg.Ticket.Id, Ct);
        if (results[1] is null)
            Assert.Equal("Used", ticket.Status);
        else
        {
            Assert.Equal("CHECKIN_TOO_EARLY", results[1]);
            Assert.Equal("Active", ticket.Status);
        }
    }

    [Fact]
    public async Task TwoAdmins_BlockingEachOther_KeepAtLeastOneActiveAdmin()
    {
        using var f = new PostgresFixture();
        AccountDto first, second;
        await using (var db = f.Open())
        {
            var accounts = new AccountService(db);
            first = await accounts.CreateAsync("admin1", "password1", "Первый", "Admin", Ct);
            second = await accounts.CreateAsync("admin2", "password1", "Второй", "Admin", Ct);
        }
        var results = await Task.WhenAll(
            Run(f, db => new AccountService(db).SetActiveAsync(first, second.Id, false, Ct)),
            Run(f, db => new AccountService(db).SetActiveAsync(second, first.Id, false, Ct)));
        Assert.Single(results, code => code is null);
        Assert.Contains(results.Single(code => code is not null), new[] { "ACCOUNT_BLOCKED", "INVALID_ACCOUNT" });
        await using var check = f.Open();
        Assert.Equal(1, await check.Accounts.CountAsync(x => x.Role == "Admin" && x.IsActive, Ct));
    }
}
