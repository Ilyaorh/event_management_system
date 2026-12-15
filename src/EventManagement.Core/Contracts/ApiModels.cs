namespace EventManagement.Core.Contracts;

// Запросы и ответы HTTP API, общие для сервера и клиента.
public sealed record LoginRequest(string Login, string Password);
public sealed record LoginResponse(string Token, AccountDto Account);
public sealed record CreateAccountRequest(string Login, string Password, string DisplayName, string Role);
public sealed record SetActiveRequest(bool IsActive);
public sealed record ResetPasswordRequest(string NewPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record SetupStatus(bool HasAccounts);
