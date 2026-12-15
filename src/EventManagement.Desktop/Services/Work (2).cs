using System.Net.Http;
using EventManagement.Core.Contracts;

namespace EventManagement.Desktop.Services;

/// <summary>
/// Набор операций для окон приложения. Каждая операция — вызов HTTP API; бизнес-логика, проверка прав
/// и работа с базой данных выполняются на сервере. Параметр actor оставлен для совместимости с окнами:
/// сервер определяет сотрудника по токену сессии, а не по данным, присланным клиентом.
/// </summary>
public sealed class Work : IAsyncDisposable
{
    public EventsApi Events { get; } = new();
    public TicketsApi Tickets { get; } = new();
    public ParticipantsApi Participants { get; } = new();
    public AccountsApi Accounts { get; } = new();
    public ReportsApi Reports { get; } = new();
    public RegistrationsApi Registrations { get; } = new();

    public static Work Open() => new();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class EventsApi
{
    public async Task<IReadOnlyList<EventDto>> ListAsync(CancellationToken ct) =>
        await Api.GetAsync<EventDto[]>("api/events", ct);

    public Task<EventDto> GetAsync(Guid id, CancellationToken ct) =>
        Api.GetAsync<EventDto>($"api/events/{id}", ct);

    public Task<EventDto> CreateAsync(CreateEventRequest request, CancellationToken ct) =>
        Api.PostAsync<EventDto>("api/events", request, ct);

    public Task<EventDto> UpdateAsync(Guid id, UpdateEventRequest request, AccountDto actor, CancellationToken ct) =>
        Api.PutAsync<EventDto>($"api/events/{id}", request, ct);

    public Task CancelAsync(Guid id, AccountDto actor, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Post, $"api/events/{id}/cancel", null, ct);
}

public sealed class ParticipantsApi
{
    public async Task<IReadOnlyList<ParticipantDto>> ListAsync(CancellationToken ct) =>
        await Api.GetAsync<ParticipantDto[]>("api/users", ct);

    public Task<ParticipantDto> GetAsync(Guid id, CancellationToken ct) =>
        Api.GetAsync<ParticipantDto>($"api/users/{id}", ct);

    public Task<ParticipantDto> CreateAsync(CreateParticipantRequest request, CancellationToken ct) =>
        Api.PostAsync<ParticipantDto>("api/users", request, ct);
}

public sealed class RegistrationsApi
{
    public Task<RegistrationWithTicket> CreateAsync(CreateRegistrationRequest request, CancellationToken ct) =>
        Api.PostAsync<RegistrationWithTicket>("api/registrations", request, ct);

    public Task CancelAsync(Guid registrationId, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Delete, $"api/registrations/{registrationId}", null, ct);
}

public sealed class TicketsApi
{
    public Task<TicketDto> GetAsync(Guid ticketId, CancellationToken ct) =>
        Api.GetAsync<TicketDto>($"api/tickets/{ticketId}", ct);

    public Task CheckInAsync(string uniqueCode, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Post, "api/tickets/check-in", new CheckInRequest(uniqueCode), ct);
}

public sealed class ReportsApi
{
    public async Task<IReadOnlyList<RegistrationRow>> RegistrationsAsync(Guid? eventId, CancellationToken ct) =>
        await Api.GetAsync<RegistrationRow[]>(eventId is null ? "api/reports/registrations" : $"api/reports/registrations?eventId={eventId}", ct);

    public Task<StatisticsDto> StatisticsAsync(CancellationToken ct) =>
        Api.GetAsync<StatisticsDto>("api/reports/statistics", ct);
}

public sealed class AccountsApi
{
    public async Task<AccountDto> LoginAsync(string login, string password, CancellationToken ct)
    {
        var response = await Api.PostAsync<LoginResponse>("api/auth/login", new LoginRequest(login ?? "", password ?? ""), ct);
        Api.Token = response.Token;
        return response.Account;
    }

    /// <summary>Создание сотрудника администратором.</summary>
    public Task<AccountDto> CreateAsync(AccountDto actor, string login, string password, string displayName, string role, CancellationToken ct) =>
        Api.PostAsync<AccountDto>("api/accounts", new CreateAccountRequest(login, password, displayName, role), ct);

    /// <summary>Первичная настройка: создание первого администратора. Сервер разрешает это только пока нет ни одной учётной записи.</summary>
    public Task<AccountDto> CreateAsync(string login, string password, string displayName, string role, CancellationToken ct) =>
        Api.PostAsync<AccountDto>("api/setup/admin", new CreateAccountRequest(login, password, displayName, Access.Admin), ct);

    public async Task<IReadOnlyList<AccountDto>> ListAsync(AccountDto actor, CancellationToken ct) =>
        await Api.GetAsync<AccountDto[]>("api/accounts", ct);

    public Task ChangeOwnPasswordAsync(AccountDto actor, string currentPassword, string newPassword, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Post, "api/accounts/me/password", new ChangePasswordRequest(currentPassword, newPassword), ct);

    public Task ResetPasswordAsync(AccountDto actor, Guid accountId, string newPassword, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Post, $"api/accounts/{accountId}/password", new ResetPasswordRequest(newPassword), ct);

    public Task SetActiveAsync(AccountDto actor, Guid accountId, bool active, CancellationToken ct) =>
        Api.SendAsync(HttpMethod.Post, $"api/accounts/{accountId}/active", new SetActiveRequest(active), ct);
}
