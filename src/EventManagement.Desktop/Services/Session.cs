using EventManagement.Core.Contracts;

namespace EventManagement.Desktop.Services;

public static class Session
{
    public static AccountDto? Account { get; set; }

    public static bool IsAdmin => Account?.Role == "Admin";

    public static string RoleTitle => Account?.Role == "Admin" ? "Администратор" : "Организатор";
}
