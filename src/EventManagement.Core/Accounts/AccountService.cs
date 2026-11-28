using System.Security.Cryptography;
using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Accounts;

public sealed class AccountService(EventManagementDbContext db)
{
    private const int Iterations = 100_000;

    public async Task<AccountDto> LoginAsync(string login, string password, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Login == (login ?? "").Trim(), cancellationToken);
        if (account is null || !Verify(password ?? "", account.PasswordHash))
            throw new DomainException("INVALID_CREDENTIALS", "Неверный логин или пароль.");
        return new AccountDto(account.Id, account.Login, account.DisplayName, account.Role);
    }

    public async Task<AccountDto> CreateAsync(string login, string password, string displayName, string role, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(displayName))
            throw new DomainException("INVALID_ACCOUNT", "Логин и имя обязательны.");
        if (string.IsNullOrEmpty(password) || password.Length < 6)
            throw new DomainException("INVALID_ACCOUNT", "Пароль должен быть не короче шести символов.");
        if (role != "Admin" && role != "Organizer")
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
        return new AccountDto(account.Id, account.Login, account.DisplayName, account.Role);
    }

    public async Task<IReadOnlyList<AccountDto>> ListAsync(CancellationToken cancellationToken)
    {
        var items = await db.Accounts.AsNoTracking().OrderBy(x => x.Login).ToListAsync(cancellationToken);
        return items.Select(x => new AccountDto(x.Id, x.Login, x.DisplayName, x.Role)).ToArray();
    }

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
