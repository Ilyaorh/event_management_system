using EventManagement.Core.Accounts;
using EventManagement.Core.Contracts;
using EventManagement.Core.Events;
using EventManagement.Core.Registrations;
using EventManagement.Core.Tickets;
using EventManagement.Core.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventManagement.Core.Data;

public static class DatabaseInitializer
{
    /// <summary>Применяет миграции. Демонстрационные данные и администратор создаются только по явному запросу.</summary>
    public static async Task InitializeAsync(EventManagementDbContext db, CancellationToken cancellationToken, DatabaseOptions? options = null)
    {
        options ??= new DatabaseOptions();
        await db.Database.MigrateAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(options.AdminLogin) && !string.IsNullOrEmpty(options.AdminPassword) && !await db.Accounts.AnyAsync(cancellationToken))
            await new AccountService(db).CreateAsync(options.AdminLogin, options.AdminPassword, "Администратор", Access.Admin, cancellationToken);
        if (options.SeedDemoData)
            await SeedDemoAsync(db, cancellationToken);
    }

    public static Task<bool> HasAccountsAsync(EventManagementDbContext db, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(cancellationToken);

    /// <summary>Демонстрационные данные: только для учебного стенда (EVENTS_SEED_DEMO=true).</summary>
    public static async Task SeedDemoAsync(EventManagementDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Events.AnyAsync(cancellationToken))
            return;
        var events = new EventService(db);
        var users = new ParticipantService(db);
        var registrations = new RegistrationService(db, events, new TicketService(db), NullLogger<RegistrationService>.Instance);
        var now = DateTimeOffset.UtcNow;
        var samples = new[]
        {
            new CreateEventRequest("IT-конференция Волга", "Доклады о разработке на .NET и базах данных", now.AddDays(12), "Волгоград, конгресс-холл", 120),
            new CreateEventRequest("Бизнес-форум", "Встречи предпринимателей и разбор кейсов", now.AddDays(20), "Волгоград, бизнес-центр", 80),
            new CreateEventRequest("Мастер-класс по C#", "Практика: пишем приложение на WPF", now.AddDays(5), "Волгоград, аудитория 214", 25),
            new CreateEventRequest("Хакатон студентов", "Командная разработка за сутки", now.AddDays(30), "Волгоград, технопарк", 60)
        };
        var created = new List<EventDto>();
        foreach (var sample in samples)
            created.Add(await events.CreateAsync(sample, cancellationToken));
        var names = new[] { "Иван Петров", "Мария Соколова", "Алексей Иванов", "Ольга Кузнецова", "Дмитрий Смирнов", "Анна Морозова", "Сергей Волков", "Елена Новикова" };
        var participants = new List<ParticipantDto>();
        foreach (var name in names)
            participants.Add(await users.CreateAsync(new CreateParticipantRequest(name), cancellationToken));
        for (var i = 0; i < participants.Count; i++)
        {
            await registrations.CreateAsync(new CreateRegistrationRequest(participants[i].Id, created[i % 3].Id), cancellationToken);
            if (i % 2 == 0)
                await registrations.CreateAsync(new CreateRegistrationRequest(participants[i].Id, created[3].Id), cancellationToken);
        }
    }
}
