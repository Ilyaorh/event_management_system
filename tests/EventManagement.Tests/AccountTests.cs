using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using EventManagement.Core.Reports;
using Xunit;

namespace EventManagement.Tests;

public class AccountTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Login_WithCorrectPassword_ReturnsRole()
    {
        using var fixture = new PostgresFixture();
        await using var db = fixture.Open();
        var service = new AccountService(db);
        await service.CreateAsync("admin", "secret12", "Админ", "Admin", Ct);
        var account = await service.LoginAsync("admin", "secret12", Ct);
        Assert.Equal("Admin", account.Role);
    }

    [Fact]
    public async Task Login_WithWrongPassword_IsRejected()
    {
        using var fixture = new PostgresFixture();
        await using var db = fixture.Open();
        var service = new AccountService(db);
        await service.CreateAsync("admin", "secret12", "Админ", "Admin", Ct);
        var error = await Assert.ThrowsAsync<DomainException>(() => service.LoginAsync("admin", "other", Ct));
        Assert.Equal("INVALID_CREDENTIALS", error.Code);
    }

    [Fact]
    public async Task CancelledEvent_RejectsReservation()
    {
        using var fixture = new PostgresFixture();
        await using var db = fixture.Open();
        var events = new EventService(db);
        var item = await events.CreateAsync(new CreateEventRequest("Форум", "", DateTimeOffset.UtcNow.AddDays(3), "Зал", 5), Ct);
        await events.CancelAsync(item.Id, new AccountDto(Guid.NewGuid(), "a", "A", "Admin"), Ct);
        var result = await events.ReserveAsync(new ReserveSpotRequest(item.Id, Guid.NewGuid()), Ct);
        Assert.Equal("EVENT_CANCELLED", result.ErrorCode);
    }

    [Fact]
    public async Task Initializer_FillsDatabaseAndStatistics()
    {
        using var fixture = new PostgresFixture();
        await using var db = fixture.Open();
        await DatabaseInitializer.InitializeAsync(db, Ct, new DatabaseOptions(SeedDemoData: true));
        var stats = await new ReportService(db).StatisticsAsync(Ct);
        Assert.Equal(4, stats.Events);
        Assert.True(stats.ActiveRegistrations > 0);
    }
}
