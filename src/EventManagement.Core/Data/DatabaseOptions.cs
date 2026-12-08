namespace EventManagement.Core.Data;

public sealed record DatabaseOptions(bool SeedDemoData = false, string? AdminLogin = null, string? AdminPassword = null);
