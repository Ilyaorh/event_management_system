namespace EventManagement.Core.Contracts;

/// <summary>Проверка прав на уровне бизнес-логики (а не только скрытием элементов интерфейса).</summary>
public static class Access
{
    public const string Admin = "Admin";
    public const string Organizer = "Organizer";

    public static void RequireStaff(AccountDto? actor)
    {
        if (actor is null || !actor.IsActive || (actor.Role != Admin && actor.Role != Organizer))
            throw new DomainException("ACCESS_DENIED", "Требуется вход в систему.");
    }

    public static void RequireAdmin(AccountDto? actor)
    {
        RequireStaff(actor);
        if (actor!.Role != Admin)
            throw new DomainException("ACCESS_DENIED", "Операция доступна только администратору.");
    }
}
