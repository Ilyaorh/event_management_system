using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using EventManagement.Core.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace EventManagement.Tests;

[Collection("api")]
public class ApiTests
{
    private const string Key = "test-api-key-0123456789";

    private static WebApplicationFactory<Program> Start(PostgresFixture fixture)
    {
        using var db = fixture.Open();
        Environment.SetEnvironmentVariable("ConnectionStrings__Events", db.Database.GetConnectionString());
        Environment.SetEnvironmentVariable("Api__Key", Key);
        return new WebApplicationFactory<Program>();
    }

    [Fact]
    public async Task WithoutKey_ProtectedEndpointsReturn401_ButHealthIsOpen()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/tickets/check-in", new CheckInRequest("x"))).StatusCode);
    }

    [Fact]
    public async Task WrongKey_Returns401()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "wrong-wrong-wrong-wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/events")).StatusCode);
    }

    [Fact]
    public async Task WithKey_CanCreateAndReadEventAndRegister()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", Key);
        var created = await client.PostAsJsonAsync("/api/events", new CreateEventRequest("API-мероприятие", "", DateTimeOffset.UtcNow.AddDays(3), "Зал", 2));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ev = (await created.Content.ReadFromJsonAsync<EventDto>())!;
        var user = (await (await client.PostAsJsonAsync("/api/users", new CreateParticipantRequest("Тест"))).Content.ReadFromJsonAsync<ParticipantDto>())!;
        var reg = await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id));
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        var repeat = await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id));
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
    }

    [Fact]
    public async Task CreateEvent_WithNonUtcOffset_IsStoredAsUtc()
    {
        using var fixture = new PostgresFixture();
        await using var factory = Start(fixture);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", Key);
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
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", Key);
        var ev = (await (await client.PostAsJsonAsync("/api/events", new CreateEventRequest("Позже", "", DateTimeOffset.UtcNow.AddDays(3), "Зал", 2))).Content.ReadFromJsonAsync<EventDto>())!;
        var user = (await (await client.PostAsJsonAsync("/api/users", new CreateParticipantRequest("Тест"))).Content.ReadFromJsonAsync<ParticipantDto>())!;
        var reg = (await (await client.PostAsJsonAsync("/api/registrations", new CreateRegistrationRequest(user.Id, ev.Id))).Content.ReadFromJsonAsync<RegistrationWithTicket>())!;
        var response = await client.PostAsJsonAsync("/api/tickets/check-in", new CheckInRequest(reg.Ticket.UniqueCode));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
