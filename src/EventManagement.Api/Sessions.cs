using System.Collections.Concurrent;
using System.Security.Cryptography;
using EventManagement.Core.Contracts;

namespace EventManagement.Api;

/// <summary>
/// Сессии сотрудников. После входа сервер выдаёт случайный токен; клиент передаёт его в заголовке
/// Authorization: Bearer. Сам токен не содержит роли: роль и признак активности читаются из базы
/// при каждом запросе, поэтому блокировка сотрудника действует сразу, без повторного входа.
/// </summary>
public sealed class SessionStore
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);
    private readonly ConcurrentDictionary<string, Session> items = new();

    public string Open(Guid accountId)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        items[token] = new Session(accountId, DateTimeOffset.UtcNow + Lifetime);
        return token;
    }

    public Guid? Find(string token)
    {
        if (!items.TryGetValue(token, out var session))
            return null;
        if (session.Expires > DateTimeOffset.UtcNow)
            return session.AccountId;
        items.TryRemove(token, out _);
        return null;
    }

    public void Close(string token) => items.TryRemove(token, out _);

    public void CloseAll(Guid accountId)
    {
        foreach (var pair in items)
            if (pair.Value.AccountId == accountId)
                items.TryRemove(pair.Key, out _);
    }

    private sealed record Session(Guid AccountId, DateTimeOffset Expires);
}

public static class Actor
{
    public const string AccountKey = "actor";
    public const string TokenKey = "token";

    public static AccountDto Of(HttpContext context) =>
        context.Items[AccountKey] as AccountDto ?? throw new DomainException("UNAUTHORIZED", "Требуется вход в систему.");

    public static string TokenOf(HttpContext context) => context.Items[TokenKey] as string ?? "";
}
