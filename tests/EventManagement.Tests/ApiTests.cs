using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventManagement.Tests;

/// <summary>HTTP API: аутентификация сотрудников, серверная проверка прав, сессии и основные сценарии клиента.</summary>
[Collection("api")]
public class ApiTests
{
    private const string Password = "Secret123";

    private static WebApplicationFactory<Program> Start(PostgresFixture fixture)
    {
        using var db = fixture.Open();
        Environment.SetEnvironmentVariable("ConnectionStrings__Events", db.Database.GetConnectionString());
        return new WebApplicationFactory<Program>();
    }

    private static async Task<AccountDto> AddAccountAsync(PostgresFixture fixture, string login, string role)
    {
        using var db = fixture.Open();
        return await new AccountService(db).CreateAsync(login, Password, "Сотрудник " + login, role, CancellationToken.None);
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> factory, string login, string password = Password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(login, password));
        response.EnsureSuccessStatusCode();
        var body = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.Token);
        return client;
    }

    private static async Task<HttpClient> StaffAsync(PostgresFixture fixture, WebApplicationFactory<Program> factory, string login, string role)
    {
        factory.CreateClient().Dispose();
        await AddAccountAsync(fixture, login, role);
        return await LoginAsync(factory, login);
    }

    private static async Task<EventDto> CreateEventAsync(HttpClient client, string title, int capacity = 2, int days = 3)
    {
        var created = await client.PostAsJsonAsync("/api/events", new CreateEventRequest(title, "", DateTimeOffset.UtcNow.AddDays(days), "Зал", capacity));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<EventDto>())!;
    }

    [Fact]
    public async Task WithoutToken_ProtectedEndpointsReturn401_ButHealthAndSetupStatusAreOpen()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/setup/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/reports/statistics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/tickets/check-in", new CheckInRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/users", new CreateParticipantRequest("Без входа"))).StatusCode);
    }

    [Fact]
    public async Task WrongToken_AndWrongPassword_Return401()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        await AddAccountAsync(fixture, "org1", Access.Organizer);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
        var wrong = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("org1", "Wrong1234"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    public async Task Organizer_CanCreateEventAndRegister_DuplicateIsConflict()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = await StaffAsync(fixture, factory, "org", Access.Organizer);
        var ev = await CreateEventAsync(client, "API-мероприятие");
        var user = (await (await client.PostAsJsonAsync("/api/users", new CreateParticipantRequest("Тест"))).Content.ReadFromJsonAsync<ParticipantDto>())!;
        var reg = await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id));
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        var repeat = await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id));
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        var rows = (await client.GetFromJsonAsync<RegistrationRow[]>($"/api/reports/registrations?eventId={ev.Id}"))!;
        Assert.Single(rows);
        var stats = (await client.GetFromJsonAsync<StatisticsDto>("/api/reports/statistics"))!;
        Assert.Equal(1, stats.ActiveRegistrations);
    }

    [Fact]
    public async Task CreateEvent_WithNonUtcOffset_IsStoredAsUtc()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = await StaffAsync(fixture, factory, "org", Access.Organizer);
        var local = new DateTimeOffset(DateTime.UtcNow.AddDays(5), TimeSpan.Zero).ToOffset(TimeSpan.FromHours(3));
        var created = await client.PostAsJsonAsync("/api/events", new CreateEventRequest("С часовым поясом", "", local, "Зал", 5));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ev = (await created.Content.ReadFromJsonAsync<EventDto>())!;
        Assert.Equal(local.UtcDateTime, ev.StartDate.UtcDateTime);
        Assert.Equal(TimeSpan.Zero, ev.StartDate.Offset);
    }

    [Fact]
    public async Task CheckIn_TooEarly_ReturnsConflict()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = await StaffAsync(fixture, factory, "org", Access.Organizer);
        var ev = await CreateEventAsync(client, "Позже");
        var user = (await (await client.PostAsJsonAsync("/api/users", new CreateParticipantRequest("Тест"))).Content.ReadFromJsonAsync<ParticipantDto>())!;
        var reg = (await (await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id))).Content.ReadFromJsonAsync<RegistrationWithTicket>())!;
        var response = await client.PostAsJsonAsync("/api/tickets/check-in", new CheckInRequest(reg.Ticket.UniqueCode));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Organizer_CannotPerformAdminOperations()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var organizer = await StaffAsync(fixture, factory, "org", Access.Organizer);
        Assert.Equal(HttpStatusCode.Forbidden, (await organizer.GetAsync("/api/accounts")).StatusCode);
        var createAdmin = await organizer.PostAsJsonAsync("/api/accounts", new CreateAccountRequest("hacker", Password, "Взломщик", Access.Admin));
        Assert.Equal(HttpStatusCode.Forbidden, createAdmin.StatusCode);
        var ev = await CreateEventAsync(organizer, "Нельзя отменить");
        Assert.Equal(HttpStatusCode.Forbidden, (await organizer.PostAsync($"/api/events/{ev.Id}/cancel", null)).StatusCode);
        var me = (await organizer.GetFromJsonAsync<AccountDto>("/api/auth/me"))!;
        Assert.Equal(HttpStatusCode.Forbidden, (await organizer.PostAsJsonAsync($"/api/accounts/{me.Id}/password", new ResetPasswordRequest("Other1234"))).StatusCode);
    }

    [Fact]
    public async Task Admin_CanManageAccounts_AndCancelEvents()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var admin = await StaffAsync(fixture, factory, "admin", Access.Admin);
        var created = await admin.PostAsJsonAsync("/api/accounts", new CreateAccountRequest("newbie", Password, "Новый организатор", Access.Organizer));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var list = (await admin.GetFromJsonAsync<AccountDto[]>("/api/accounts"))!;
        Assert.Contains(list, x => x.Login == "newbie" && x.Role == Access.Organizer);
        var newbie = await LoginAsync(factory, "newbie");
        Assert.Equal(HttpStatusCode.OK, (await newbie.GetAsync("/api/events")).StatusCode);
        var ev = await CreateEventAsync(admin, "Отменяемое");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/events/{ev.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task BlockedAfterLogin_CannotContinue()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var admin = await StaffAsync(fixture, factory, "admin", Access.Admin);
        var organizer = await StaffAsync(fixture, factory, "org", Access.Organizer);
        var me = (await organizer.GetFromJsonAsync<AccountDto>("/api/auth/me"))!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/accounts/{me.Id}/active", new SetActiveRequest(false))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await organizer.GetAsync("/api/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await organizer.PostAsJsonAsync("/api/users", new CreateParticipantRequest("После блокировки"))).StatusCode);
        var again = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("org", Password));
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
    }

    [Fact]
    public async Task Logout_InvalidatesToken()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var organizer = await StaffAsync(fixture, factory, "org", Access.Organizer);
        Assert.Equal(HttpStatusCode.OK, (await organizer.GetAsync("/api/events")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await organizer.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await organizer.GetAsync("/api/events")).StatusCode);
    }

    [Fact]
    public async Task FirstAdmin_OnlyWhenNoAccountsExist()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        Assert.False((await client.GetFromJsonAsync<SetupStatus>("/api/setup/status"))!.HasAccounts);
        var first = await client.PostAsJsonAsync("/api/setup/admin", new CreateAccountRequest("root", Password, "Администратор", Access.Organizer));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(Access.Admin, (await first.Content.ReadFromJsonAsync<AccountDto>())!.Role);
        Assert.True((await client.GetFromJsonAsync<SetupStatus>("/api/setup/status"))!.HasAccounts);
        var second = await client.PostAsJsonAsync("/api/setup/admin", new CreateAccountRequest("root2", Password, "Ещё один", Access.Admin));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var admin = await LoginAsync(factory, "root");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/accounts")).StatusCode);
    }
}
