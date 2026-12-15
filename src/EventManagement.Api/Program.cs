using EventManagement.Api;
using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Reports;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// Строка подключения к PostgreSQL есть только у сервера (ConnectionStrings__Events). Клиентское приложение её не знает.
var connection = builder.Configuration.GetConnectionString("Events")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Events (см. .env.example).");
builder.Services.AddDbContext<EventManagementDbContext>(options => options.UseNpgsql(connection));
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<IEventCapacityService>(provider => provider.GetRequiredService<EventService>());
builder.Services.AddScoped<ParticipantService>();
builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<RegistrationService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddSingleton<SessionStore>();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var options = new DatabaseOptions(
        SeedDemoData: builder.Configuration.GetValue<bool>("Database:SeedDemo"),
        AdminLogin: builder.Configuration["Database:AdminLogin"],
        AdminPassword: builder.Configuration["Database:AdminPassword"]);
    await DatabaseInitializer.InitializeAsync(scope.ServiceProvider.GetRequiredService<EventManagementDbContext>(), CancellationToken.None, options);
}

// Ошибки бизнес-правил возвращаются клиенту как { code, message } с подходящим HTTP-кодом.
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
    }
    catch (DomainException error)
    {
        context.Response.StatusCode = error.Code switch
        {
            "UNAUTHORIZED" or "INVALID_CREDENTIALS" => StatusCodes.Status401Unauthorized,
            "ACCESS_DENIED" or "ACCOUNT_BLOCKED" => StatusCodes.Status403Forbidden,
            "EVENT_NOT_FOUND" or "USER_NOT_FOUND" or "REGISTRATION_NOT_FOUND" or "TICKET_NOT_FOUND" or "ACCOUNT_NOT_FOUND" => StatusCodes.Status404NotFound,
            "EVENT_FULL" or "EVENT_CANCELLED" or "EVENT_STARTED" or "DUPLICATE_REGISTRATION" or "TICKET_ALREADY_GENERATED" or "TICKET_NOT_ACTIVE" or "ALREADY_CHECKED_IN" or "CAPACITY_INVALID" or "REGISTRATION_CANCELLED" or "CHECKIN_TOO_EARLY" or "CHECKIN_CLOSED" or "LOGIN_EXISTS" or "SETUP_DONE" => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        await context.Response.WriteAsJsonAsync(new { code = error.Code, message = error.Message }, context.RequestAborted);
    }
});

// Аутентификация: все /api/* кроме входа и первичной настройки требуют токен сессии.
// Учётная запись читается из базы при каждом запросе: заблокированный сотрудник сразу теряет доступ.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/auth/login") && !path.StartsWithSegments("/api/setup"))
    {
        var header = context.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.Ordinal) ? header.Substring(7).Trim() : "";
        var sessions = context.RequestServices.GetRequiredService<SessionStore>();
        var accountId = token.Length == 0 ? null : sessions.Find(token);
        if (accountId is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { code = "UNAUTHORIZED", message = "Требуется вход в систему." });
            return;
        }
        var db = context.RequestServices.GetRequiredService<EventManagementDbContext>();
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == accountId.Value, context.RequestAborted);
        if (account is null || !account.IsActive)
        {
            sessions.Close(token);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { code = "ACCOUNT_BLOCKED", message = "Учётная запись заблокирована или удалена. Войдите снова." });
            return;
        }
        var actor = new AccountDto(account.Id, account.Login, account.DisplayName, account.Role, account.IsActive);
        Access.RequireStaff(actor);
        context.Items[Actor.AccountKey] = actor;
        context.Items[Actor.TokenKey] = token;
    }
    await next(context);
});

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Первичная настройка: создать администратора можно только пока в базе нет ни одной учётной записи.
app.MapGet("/api/setup/status", async (EventManagementDbContext db, CancellationToken ct) =>
    Results.Ok(new SetupStatus(await DatabaseInitializer.HasAccountsAsync(db, ct))));
app.MapPost("/api/setup/admin", async (CreateAccountRequest request, EventManagementDbContext db, AccountService accounts, CancellationToken ct) =>
{
    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    // Два одновременных запроса первичной настройки выполняются по очереди.
    await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7001)", ct);
    if (await db.Accounts.AnyAsync(ct))
        throw new DomainException("SETUP_DONE", "Первичная настройка уже выполнена. Новые учётные записи создаёт администратор.");
    var created = await accounts.CreateAsync(request.Login, request.Password, request.DisplayName, Access.Admin, ct);
    await transaction.CommitAsync(ct);
    return Results.Created($"/api/accounts/{created.Id}", created);
});

// Сессия
app.MapPost("/api/auth/login", async (LoginRequest request, AccountService accounts, SessionStore sessions, CancellationToken ct) =>
{
    var account = await accounts.LoginAsync(request.Login, request.Password, ct);
    return Results.Ok(new LoginResponse(sessions.Open(account.Id), account));
});
app.MapPost("/api/auth/logout", (HttpContext context, SessionStore sessions) =>
{
    sessions.Close(Actor.TokenOf(context));
    return Results.NoContent();
});
app.MapGet("/api/auth/me", (HttpContext context) => Results.Ok(Actor.Of(context)));

// Мероприятия
app.MapGet("/api/events", async (EventService events, CancellationToken ct) => Results.Ok(await events.ListAsync(ct)));
app.MapGet("/api/events/{id:guid}", async (Guid id, EventService events, CancellationToken ct) => Results.Ok(await events.GetAsync(id, ct)));
app.MapPost("/api/events", async (CreateEventRequest request, EventService events, CancellationToken ct) =>
{
    var item = await events.CreateAsync(request, ct);
    return Results.Created($"/api/events/{item.Id}", item);
});
app.MapPut("/api/events/{id:guid}", async (Guid id, UpdateEventRequest request, HttpContext context, EventService events, CancellationToken ct) =>
    Results.Ok(await events.UpdateAsync(id, request, Actor.Of(context), ct)));
app.MapPost("/api/events/{id:guid}/cancel", async (Guid id, HttpContext context, EventService events, CancellationToken ct) =>
{
    await events.CancelAsync(id, Actor.Of(context), ct);
    return Results.NoContent();
});

// Участники
app.MapGet("/api/users", async (ParticipantService users, CancellationToken ct) => Results.Ok(await users.ListAsync(ct)));
app.MapPost("/api/users", async (CreateParticipantRequest request, ParticipantService users, CancellationToken ct) =>
{
    var user = await users.CreateAsync(request, ct);
    return Results.Created($"/api/users/{user.Id}", user);
});
app.MapGet("/api/users/{id:guid}", async (Guid id, ParticipantService users, CancellationToken ct) => Results.Ok(await users.GetAsync(id, ct)));

// Регистрации и билеты
app.MapPost("/api/registrations", async (CreateRegistrationRequest request, RegistrationService registrations, CancellationToken ct) =>
    Results.Ok(await registrations.CreateAsync(request, ct)));
app.MapDelete("/api/registrations/{id:guid}", async (Guid id, RegistrationService registrations, CancellationToken ct) =>
{
    await registrations.CancelAsync(id, ct);
    return Results.NoContent();
});
app.MapGet("/api/tickets/{id:guid}", async (Guid id, ITicketService tickets, CancellationToken ct) => Results.Ok(await tickets.GetAsync(id, ct)));
app.MapGet("/api/tickets/{id:guid}/qr", async (Guid id, ITicketService tickets, CancellationToken ct) =>
    Results.File((await tickets.GetAsync(id, ct)).QrCodeImage, "image/png"));
app.MapPost("/api/tickets/check-in", async (CheckInRequest request, ITicketService tickets, CancellationToken ct) =>
{
    await tickets.CheckInAsync(request.UniqueCode, ct);
    return Results.NoContent();
});

// Отчёты
app.MapGet("/api/reports/registrations", async (Guid? eventId, ReportService reports, CancellationToken ct) =>
    Results.Ok(await reports.RegistrationsAsync(eventId, ct)));
app.MapGet("/api/reports/statistics", async (ReportService reports, CancellationToken ct) =>
    Results.Ok(await reports.StatisticsAsync(ct)));

// Учётные записи сотрудников: права проверяет AccountService (только администратор, кроме смены своего пароля).
app.MapGet("/api/accounts", async (HttpContext context, AccountService accounts, CancellationToken ct) =>
    Results.Ok(await accounts.ListAsync(Actor.Of(context), ct)));
app.MapPost("/api/accounts", async (CreateAccountRequest request, HttpContext context, AccountService accounts, CancellationToken ct) =>
{
    var created = await accounts.CreateAsync(Actor.Of(context), request.Login, request.Password, request.DisplayName, request.Role, ct);
    return Results.Created($"/api/accounts/{created.Id}", created);
});
app.MapPost("/api/accounts/{id:guid}/active", async (Guid id, SetActiveRequest request, HttpContext context, AccountService accounts, SessionStore sessions, CancellationToken ct) =>
{
    await accounts.SetActiveAsync(Actor.Of(context), id, request.IsActive, ct);
    if (!request.IsActive)
        sessions.CloseAll(id);
    return Results.NoContent();
});
app.MapPost("/api/accounts/{id:guid}/password", async (Guid id, ResetPasswordRequest request, HttpContext context, AccountService accounts, CancellationToken ct) =>
{
    await accounts.ResetPasswordAsync(Actor.Of(context), id, request.NewPassword, ct);
    return Results.NoContent();
});
app.MapPost("/api/accounts/me/password", async (ChangePasswordRequest request, HttpContext context, AccountService accounts, CancellationToken ct) =>
{
    await accounts.ChangeOwnPasswordAsync(Actor.Of(context), request.CurrentPassword, request.NewPassword, ct);
    return Results.NoContent();
});

app.Run();

public partial class Program;
