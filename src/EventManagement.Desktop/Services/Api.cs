using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EventManagement.Core.Contracts;

namespace EventManagement.Desktop.Services;

/// <summary>
/// Клиент HTTP API. Приложение не подключается к PostgreSQL и не хранит параметров базы данных:
/// все операции выполняет сервер. Адрес сервера берётся (по порядку) из переменной EVENTS_API_URL,
/// appsettings.local.json или appsettings.json (ключ ApiUrl), исходный код менять не нужно.
/// </summary>
public static class Api
{
    public const string DefaultUrl = "http://localhost:5090";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static HttpClient? client;

    /// <summary>Токен текущей сессии, выданный сервером при входе.</summary>
    public static string? Token { get; set; }

    public static string BaseUrl
    {
        get
        {
            var value = Environment.GetEnvironmentVariable("EVENTS_API_URL");
            if (string.IsNullOrWhiteSpace(value))
                value = ReadSetting("appsettings.local.json") ?? ReadSetting("appsettings.json");
            return string.IsNullOrWhiteSpace(value) ? DefaultUrl : value.Trim().TrimEnd('/');
        }
    }

    private static HttpClient Client => client ??= new HttpClient
    {
        BaseAddress = new Uri(BaseUrl + "/"),
        Timeout = TimeSpan.FromSeconds(30)
    };

    public static Task<T> GetAsync<T>(string path, CancellationToken ct) => SendAsync<T>(HttpMethod.Get, path, null, ct);

    public static Task<T> PostAsync<T>(string path, object? body, CancellationToken ct) => SendAsync<T>(HttpMethod.Post, path, body, ct);

    public static Task<T> PutAsync<T>(string path, object? body, CancellationToken ct) => SendAsync<T>(HttpMethod.Put, path, body, ct);

    public static async Task SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await RawAsync(method, path, body, ct);
    }

    public static async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await RawAsync(method, path, body, ct);
        var value = await response.Content.ReadFromJsonAsync<T>(Json, ct);
        return value ?? throw new DomainException("EMPTY_RESPONSE", "Сервер вернул пустой ответ.");
    }

    /// <summary>Завершение сессии на сервере; ошибки не показываются (сессия на клиенте уже сброшена).</summary>
    public static async Task LogoutAsync(string token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await Client.SendAsync(request);
        }
        catch (Exception error)
        {
            AppLog.Error(error, "logout");
        }
    }

    private static async Task<HttpResponseMessage> RawAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path.TrimStart('/'));
        if (!string.IsNullOrEmpty(Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        var response = await Client.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
            return response;
        var status = (int)response.StatusCode;
        ApiError? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<ApiError>(Json, ct);
        }
        catch (Exception)
        {
            // тело ответа не в формате { code, message }
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            Token = null;
        response.Dispose();
        throw new DomainException(error?.Code ?? "HTTP_" + status, error?.Message ?? "Сервер вернул ошибку " + status + ".");
    }

    private static string? ReadSetting(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path))
            return null;
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.TryGetProperty("ApiUrl", out var value) ? value.GetString() : null;
    }

    private sealed record ApiError(string? Code, string? Message);
}
