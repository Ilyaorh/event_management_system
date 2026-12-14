using System.Security.Cryptography;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Accounts;

public sealed class AccountService(EventManagementDbContext db)
{
    private const int Iterations = 100_000;
    public const int MinPasswordLength = 8;

    public async Task<AccountDto> LoginAsync(string login, string password, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Login == (login ?? "").Trim(), cancellationToken);
        if (account is null || !Verify(password ?? "", account.PasswordHash))
            throw new DomainException("INVALID_CREDENTIALS", "Неверный логин или пароль.");
        if (!account.IsActive)
            throw new DomainException("ACCOUNT_BLOCKED", "Учётная запись заблокирована. Обратитесь к администратору.");
        return ToDto(account);
    }

    /// <summary>Создание учётной записи. Для вызова из интерфейса используйте CreateAsync(actor, ...): только администратор.</summary>
    public async Task<AccountDto> CreateAsync(AccountDto actor, string login, string password, string displayName, string role, CancellationToken cancellationToken)
    {
        Access.RequireAdmin(actor);
        return await CreateAsync(login, password, displayName, role, cancellationToken);
    }

    /// <summary>Создание без проверки актёра: первичная настройка (первый администратор) и тесты.</summary>
    public async Task<AccountDto> CreateAsync(string login, string password, string displayName, string role, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(displayName))
            throw new DomainException("INVALID_ACCOUNT", "Логин и имя обязательны.");
        if (login.Trim().Length > 64 || displayName.Trim().Length > 200)
            throw new DomainException("INVALID_ACCOUNT", "Слишком длинный логин или имя.");
        ValidatePassword(password);
        if (role != Access.Admin && role != Access.Organizer)
            throw new DomainException("INVALID_ACCOUNT", "Неизвестная роль.");
        if (await db.Accounts.AnyAsync(x => x.Login == login.Trim(), cancellationToken))
            throw new DomainException("LOGIN_EXISTS", "Такой логин уже занят.");
        var account = new AccountRecord
        {
            Id = Guid.NewGuid(),
            Login = login.Trim(),
            PasswordHash = Hash(password),
            DisplayName = displayName.Trim(),
            Role = role
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(account);
    }

    public async Task<IReadOnlyList<AccountDto>> ListAsync(AccountDto actor, CancellationToken cancellationToken)
    {
        Access.RequireAdmin(actor);
        var items = await db.Accounts.AsNoTracking().OrderBy(x => x.Login).ToListAsync(cancellationToken);
        return items.Select(ToDto).ToArray();
    }

    /// <summary>Смена собственного пароля: нужен действующий пароль.</summary>
    public async Task ChangeOwnPasswordAsync(AccountDto actor, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        Access.RequireStaff(actor);
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == actor.Id, cancellationToken)
            ?? throw new DomainException("ACCOUNT_NOT_FOUND", "Учётная запись не найдена.");
        if (!account.IsActive || !Verify(currentPassword ?? "", account.PasswordHash))
            throw new DomainException("INVALID_CREDENTIALS", "Текущий пароль указан неверно.");
        ValidatePassword(newPassword);
        account.PasswordHash = Hash(newPassword);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Сброс пароля другого сотрудника — только администратор.</summary>
    public async Task ResetPasswordAsync(AccountDto actor, Guid accountId, string newPassword, CancellationToken cancellationToken)
    {
        Access.RequireAdmin(actor);
        ValidatePassword(newPassword);
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken)
            ?? throw new DomainException("ACCOUNT_NOT_FOUND", "Учётная запись не найдена.");
        account.PasswordHash = Hash(newPassword);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Блокировка/разблокировка — только администратор. Себя и последнего активного администратора заблокировать нельзя.
    /// Все записи администраторов блокируются в одном порядке (по Id) до конца транзакции, поэтому одновременная
    /// блокировка нескольких администраторов выполняется последовательно и всегда оставляет хотя бы одного активного.
    /// Заблокированный тем временем администратор выполнить операцию не может.
    /// </summary>
    public async Task SetActiveAsync(AccountDto actor, Guid accountId, bool active, CancellationToken cancellationToken)
    {
        Access.RequireAdmin(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var admins = await db.Accounts
                .FromSqlRaw("SELECT * FROM \"Accounts\" WHERE \"Role\" = 'Admin' ORDER BY \"Id\" FOR UPDATE")
                .AsNoTracking().ToListAsync(cancellationToken);
            if (!admins.Any(x => x.Id == actor.Id && x.IsActive))
                throw new DomainException("ACCOUNT_BLOCKED", "Учётная запись администратора заблокирована или удалена.");
            var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken)
                ?? throw new DomainException("ACCOUNT_NOT_FOUND", "Учётная запись не найдена.");
            if (!active)
            {
                if (account.Id == actor.Id)
                    throw new DomainException("INVALID_ACCOUNT", "Нельзя заблокировать собственную учётную запись.");
                if (account.Role == Access.Admin && !admins.Any(x => x.Id != account.Id && x.IsActive))
                    throw new DomainException("INVALID_ACCOUNT", "Нельзя заблокировать последнего администратора.");
            }
            account.IsActive = active;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
    }

    /// <summary>Требования: не короче 8 символов, хотя бы одна буква и одна цифра.</summary>
    public static void ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength || password.Length > 128
            || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new DomainException("WEAK_PASSWORD", "Пароль: от 8 до 128 символов, минимум одна буква и одна цифра.");
    }

    private static AccountDto ToDto(AccountRecord x) => new(x.Id, x.Login, x.DisplayName, x.Role, x.IsActive);

    private static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    private static bool Verify(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 2)
            return false;
        var salt = Convert.FromBase64String(parts[0]);
        var expected = Convert.FromBase64String(parts[1]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
