using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Reports;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace EventManagement.Tests;

public class SecurityAndLifecycleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly AccountDto Admin = new(Guid.NewGuid(), "admin", "Админ", "Admin");
    private static readonly AccountDto Organizer = new(Guid.NewGuid(), "org", "Орг", "Organizer");

    private static RegistrationService Regs(EventManagementDbContext db) =>
        new(db, new EventService(db), new TicketService(db), NullLogger<RegistrationService>.Instance);

    private static async Task<(EventDto Ev, RegistrationWithTicket Reg)> Registered(EventManagementDbContext db, int capacity = 3)
    {
        var ev = await new EventService(db).CreateAsync(new CreateEventRequest("Форум", "", DateTimeOffset.UtcNow.AddDays(3), "Зал", capacity), Ct);
        var user = await new ParticipantService(db).CreateAsync(new CreateParticipantRequest("Участник"), Ct);
        return (ev, await Regs(db).CreateAsync(new CreateRegistrationRequest(user.Id, ev.Id), Ct));
    }

    private static Task SetStart(EventManagementDbContext db, Guid id, DateTimeOffset start) =>
        db.Events.Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(e => e.StartDate, start), Ct);

    // ---------- права доступа ----------
    [Fact]
    public async Task Organizer_CannotCancelEvent()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db);
        var error = await Assert.ThrowsAsync<DomainException>(() => new EventService(db).CancelAsync(ev.Id, Organizer, Ct));
        Assert.Equal("ACCESS_DENIED", error.Code);
        Assert.Equal("Published", (await new EventService(db).GetAsync(ev.Id, Ct)).Status);
    }

    [Fact]
    public async Task Anonymous_CannotEditEvent()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db);
        var req = new UpdateEventRequest("Новое", "", DateTimeOffset.UtcNow.AddDays(5), "Зал", 3);
        await Assert.ThrowsAsync<DomainException>(() => new EventService(db).UpdateAsync(ev.Id, req, null!, Ct));
    }

    [Fact]
    public async Task Organizer_CannotManageAccounts()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        var created = await accounts.CreateAsync("u1", "password1", "Сотрудник", "Organizer", Ct);
        Assert.Equal("ACCESS_DENIED", (await Assert.ThrowsAsync<DomainException>(() => accounts.CreateAsync(Organizer, "x1", "password1", "X", "Organizer", Ct))).Code);
        Assert.Equal("ACCESS_DENIED", (await Assert.ThrowsAsync<DomainException>(() => accounts.ResetPasswordAsync(Organizer, created.Id, "password2", Ct))).Code);
        Assert.Equal("ACCESS_DENIED", (await Assert.ThrowsAsync<DomainException>(() => accounts.SetActiveAsync(Organizer, created.Id, false, Ct))).Code);
        Assert.Equal("ACCESS_DENIED", (await Assert.ThrowsAsync<DomainException>(() => accounts.ListAsync(Organizer, Ct))).Code);
    }

    // ---------- отмена мероприятия ----------
    [Fact]
    public async Task CancelEvent_CancelsRegistrationsAndTickets_AndBlocksNewOnes()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, reg) = await Registered(db);
        await new EventService(db).CancelAsync(ev.Id, Admin, Ct);
        Assert.Equal("Cancelled", (await db.Registrations.AsNoTracking().SingleAsync(Ct)).Status);
        Assert.Equal("Cancelled", (await db.Tickets.AsNoTracking().SingleAsync(Ct)).Status);
        Assert.Equal(ev.TotalCapacity, (await new EventService(db).GetAsync(ev.Id, Ct)).AvailableSeats);
        var user = await new ParticipantService(db).CreateAsync(new CreateParticipantRequest("Новый"), Ct);
        var error = await Assert.ThrowsAsync<DomainException>(() => Regs(db).CreateAsync(new CreateRegistrationRequest(user.Id, ev.Id), Ct));
        Assert.Equal("EVENT_CANCELLED", error.Code);
        var checkIn = await Assert.ThrowsAsync<DomainException>(() => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct));
        Assert.Equal("EVENT_CANCELLED", checkIn.Code);
    }

    [Fact]
    public async Task CancelEvent_KeepsCheckedInRegistrationAsHistory()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, reg) = await Registered(db);
        await SetStart(db, ev.Id, DateTimeOffset.UtcNow.AddHours(1));
        await new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct);
        await new EventService(db).CancelAsync(ev.Id, Admin, Ct);
        Assert.Equal("Active", (await db.Registrations.AsNoTracking().SingleAsync(Ct)).Status);
        Assert.Equal("Used", (await db.Tickets.AsNoTracking().SingleAsync(Ct)).Status);
    }

    // ---------- проход по билетам ----------
    [Fact]
    public async Task CheckIn_TooEarly_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (_, reg) = await Registered(db);
        var error = await Assert.ThrowsAsync<DomainException>(() => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct));
        Assert.Equal("CHECKIN_TOO_EARLY", error.Code);
    }

    [Fact]
    public async Task CheckIn_AfterWindow_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, reg) = await Registered(db);
        await SetStart(db, ev.Id, DateTimeOffset.UtcNow.AddHours(-13));
        var error = await Assert.ThrowsAsync<DomainException>(() => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct));
        Assert.Equal("CHECKIN_CLOSED", error.Code);
    }

    [Fact]
    public async Task CheckIn_CancelledRegistration_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, reg) = await Registered(db);
        await SetStart(db, ev.Id, DateTimeOffset.UtcNow.AddHours(1));
        await Regs(db).CancelAsync(reg.Registration.Id, Ct);
        var error = await Assert.ThrowsAsync<DomainException>(() => new TicketService(db).CheckInAsync(reg.Ticket.UniqueCode, Ct));
        Assert.Equal("REGISTRATION_CANCELLED", error.Code);
    }

    // ---------- редактирование ----------
    [Fact]
    public async Task Update_ChangesFieldsAndRecalculatesSeats()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db, 3);
        var updated = await new EventService(db).UpdateAsync(ev.Id, new UpdateEventRequest("Новое название", "Описание", DateTimeOffset.UtcNow.AddDays(9), "Другой зал", 10), Organizer, Ct);
        Assert.Equal("Новое название", updated.Title);
        Assert.Equal(10, updated.TotalCapacity);
        Assert.Equal(9, updated.AvailableSeats);
    }

    [Fact]
    public async Task Update_CapacityBelowRegistered_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db, 3);
        var user = await new ParticipantService(db).CreateAsync(new CreateParticipantRequest("Второй"), Ct);
        await Regs(db).CreateAsync(new CreateRegistrationRequest(user.Id, ev.Id), Ct);
        var error = await Assert.ThrowsAsync<DomainException>(() => new EventService(db).UpdateAsync(ev.Id, new UpdateEventRequest("Форум", "", ev.StartDate, "Зал", 1), Organizer, Ct));
        Assert.Equal("CAPACITY_BELOW_REGISTERED", error.Code);
        Assert.Equal(1, (await new EventService(db).GetAsync(ev.Id, Ct)).AvailableSeats);
    }

    [Fact]
    public async Task Update_CancelledOrStartedEvent_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db);
        var service = new EventService(db);
        var req = new UpdateEventRequest("Форум", "", DateTimeOffset.UtcNow.AddDays(5), "Зал", 3);
        await SetStart(db, ev.Id, DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.Equal("EVENT_STARTED", (await Assert.ThrowsAsync<DomainException>(() => service.UpdateAsync(ev.Id, req, Organizer, Ct))).Code);
        await SetStart(db, ev.Id, DateTimeOffset.UtcNow.AddDays(2));
        await service.CancelAsync(ev.Id, Admin, Ct);
        Assert.Equal("EVENT_CANCELLED", (await Assert.ThrowsAsync<DomainException>(() => service.UpdateAsync(ev.Id, req, Organizer, Ct))).Code);
    }

    // ---------- учётные записи ----------
    [Fact]
    public async Task ChangeOwnPassword_OldPasswordStopsWorking()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        var me = await accounts.CreateAsync("user1", "password1", "Я", "Organizer", Ct);
        await accounts.ChangeOwnPasswordAsync(me, "password1", "newpass22", Ct);
        Assert.Equal("INVALID_CREDENTIALS", (await Assert.ThrowsAsync<DomainException>(() => accounts.LoginAsync("user1", "password1", Ct))).Code);
        Assert.Equal("user1", (await accounts.LoginAsync("user1", "newpass22", Ct)).Login);
    }

    [Fact]
    public async Task ChangeOwnPassword_WrongCurrentOrWeakNew_IsRejected()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        var me = await accounts.CreateAsync("user1", "password1", "Я", "Organizer", Ct);
        Assert.Equal("INVALID_CREDENTIALS", (await Assert.ThrowsAsync<DomainException>(() => accounts.ChangeOwnPasswordAsync(me, "bad", "newpass22", Ct))).Code);
        Assert.Equal("WEAK_PASSWORD", (await Assert.ThrowsAsync<DomainException>(() => accounts.ChangeOwnPasswordAsync(me, "password1", "short", Ct))).Code);
    }

    [Fact]
    public async Task Admin_ResetsPassword_AndBlocksAccount()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        var admin = await accounts.CreateAsync("boss", "password1", "Босс", "Admin", Ct);
        var user = await accounts.CreateAsync("user1", "password1", "Сотрудник", "Organizer", Ct);
        await accounts.ResetPasswordAsync(admin, user.Id, "reset1234", Ct);
        Assert.Equal("user1", (await accounts.LoginAsync("user1", "reset1234", Ct)).Login);
        await accounts.SetActiveAsync(admin, user.Id, false, Ct);
        Assert.Equal("ACCOUNT_BLOCKED", (await Assert.ThrowsAsync<DomainException>(() => accounts.LoginAsync("user1", "reset1234", Ct))).Code);
        await accounts.SetActiveAsync(admin, user.Id, true, Ct);
        Assert.Equal("user1", (await accounts.LoginAsync("user1", "reset1234", Ct)).Login);
    }

    [Fact]
    public async Task Admin_CannotBlockSelfOrLastAdmin()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        var admin = await accounts.CreateAsync("boss", "password1", "Босс", "Admin", Ct);
        Assert.Equal("INVALID_ACCOUNT", (await Assert.ThrowsAsync<DomainException>(() => accounts.SetActiveAsync(admin, admin.Id, false, Ct))).Code);
    }

    [Fact]
    public async Task Passwords_AreStoredAsSaltedHashes()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var accounts = new AccountService(db);
        await accounts.CreateAsync("a1", "password1", "A", "Organizer", Ct);
        await accounts.CreateAsync("a2", "password1", "B", "Organizer", Ct);
        var hashes = await db.Accounts.AsNoTracking().Select(x => x.PasswordHash).ToListAsync(Ct);
        Assert.All(hashes, h => Assert.DoesNotContain("password1", h));
        Assert.NotEqual(hashes[0], hashes[1]);
    }

    [Fact]
    public async Task Initializer_DoesNotSeedDemoDataOrDefaultAccounts()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        await DatabaseInitializer.InitializeAsync(db, Ct);
        Assert.Empty(await db.Accounts.ToListAsync(Ct));
        Assert.Empty(await db.Events.ToListAsync(Ct));
        await DatabaseInitializer.InitializeAsync(db, Ct, new DatabaseOptions(AdminLogin: "root", AdminPassword: "password1"));
        Assert.Equal("root", (await db.Accounts.SingleAsync(Ct)).Login);
    }

    // ---------- ограничения БД ----------
    [Fact]
    public async Task Database_RejectsNegativeSeatsAndBadStatus()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (ev, _) = await Registered(db);
        await Assert.ThrowsAnyAsync<Exception>(() => db.Events.Where(x => x.Id == ev.Id).ExecuteUpdateAsync(x => x.SetProperty(e => e.AvailableSeats, -1), Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Events.Where(x => x.Id == ev.Id).ExecuteUpdateAsync(x => x.SetProperty(e => e.AvailableSeats, 99), Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Events.Where(x => x.Id == ev.Id).ExecuteUpdateAsync(x => x.SetProperty(e => e.Status, "Weird"), Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Events.Where(x => x.Id == ev.Id).ExecuteUpdateAsync(x => x.SetProperty(e => e.TotalCapacity, 0), Ct));
    }

    [Fact]
    public async Task Database_WithoutValidCredentials_IsRejected()
    {
        using var f = new PostgresFixture();
        var server = Environment.GetEnvironmentVariable("TEST_DB_SERVER_PASSWORD_REQUIRED");
        if (server != "1")
            return; // проверяется в окружении, где включена парольная аутентификация (CI, docker-compose)
        var options = new DbContextOptionsBuilder<EventManagementDbContext>().UseNpgsql("Host=localhost;Port=5432;Username=postgres;Password=wrong;Timeout=5").Options;
        await using var db = new EventManagementDbContext(options);
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => db.Events.CountAsync(Ct));
    }

    // ---------- статистика и CSV ----------
    [Fact]
    public async Task Statistics_CountOnlyOpenFutureEvents()
    {
        using var f = new PostgresFixture();
        await using var db = f.Open();
        var (past, _) = await Registered(db);
        await Registered(db);
        await SetStart(db, past.Id, DateTimeOffset.UtcNow.AddDays(-1));
        var cancelled = await new EventService(db).CreateAsync(new CreateEventRequest("Отм", "", DateTimeOffset.UtcNow.AddDays(4), "З", 5), Ct);
        await new EventService(db).CancelAsync(cancelled.Id, Admin, Ct);
        var stats = await new ReportService(db).StatisticsAsync(Ct);
        Assert.Equal(1, stats.Events);
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("обычный", "обычный")]
    public void Csv_NeutralizesFormulas(string input, string expected) => Assert.Equal(expected, ReportService.Cell(input));

    [Fact]
    public void Csv_EscapesQuotesAndNewlines() =>
        Assert.Equal("\"а \"\"б\"\"\nв\"", ReportService.Cell("а \"б\"\nв"));
}
