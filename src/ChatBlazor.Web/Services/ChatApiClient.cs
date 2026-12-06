using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ChatBlazor.Contracts.Auth;
using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Messages;
using ChatBlazor.Contracts.Users;

namespace ChatBlazor.Web.Services;

public sealed record ApiResult(bool IsSuccess, string? ErrorMessage)
{
    public static ApiResult Success() => new(true, null);
    public static ApiResult Failure(string error) => new(false, error);
}

public sealed record ApiResult<T>(bool IsSuccess, T? Data, string? ErrorMessage)
{
    public static ApiResult<T> Success(T data) => new(true, data, null);
    public static ApiResult<T> Failure(string error) => new(false, default, error);
}

public sealed class ChatApiClient(HttpClient httpClient)
{
    public Task<ApiResult<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct = default) =>
        PostJsonAsync<RegisterRequest, AuthResponse>(
            "api/auth/register",
            request,
            "Nie udało się utworzyć konta.",
            ct);

    public Task<ApiResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        PostJsonAsync<LoginRequest, AuthResponse>(
            "api/auth/login",
            request,
            "Nieprawidłowy login lub hasło.",
            ct);

    public Task<ApiResult<AuthResponse>> RefreshAsync(CancellationToken ct = default) =>
        PostJsonAsync<RefreshTokenRequest, AuthResponse>(
            "api/auth/refresh",
            new RefreshTokenRequest(null),
            "Nie udało się odświeżyć sesji.",
            ct);

    public async Task<ApiResult> LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await httpClient.PostAsync("api/auth/logout", content: null, ct);
            if (response.IsSuccessStatusCode)
            {
                return ApiResult.Success();
            }

            var error = await ExtractErrorMessageAsync(response, "Nie udało się wylogować.", ct);
            return ApiResult.Failure(error);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiResult.Failure("Nie można połączyć się z serwerem.");
        }
    }

    public Task<ApiResult<IReadOnlyList<UserDto>>> SearchUsersAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Task.FromResult(ApiResult<IReadOnlyList<UserDto>>.Success([]));
        }

        var url = $"api/users?q={Uri.EscapeDataString(query.Trim())}";
        return GetJsonAsync<IReadOnlyList<UserDto>>(url, "Nie udało się wyszukać użytkowników.", ct);
    }

    public Task<ApiResult<IReadOnlyList<ChatSummaryDto>>> GetChatsAsync(CancellationToken ct = default) =>
        GetJsonAsync<IReadOnlyList<ChatSummaryDto>>("api/chats", "Nie udało się pobrać listy konwersacji.", ct);

    public Task<ApiResult<ChatSummaryDto>> CreateDirectChatAsync(Guid otherUserId, CancellationToken ct = default) =>
        PostJsonAsync<CreateDirectChatRequest, ChatSummaryDto>(
            "api/chats/direct",
            new CreateDirectChatRequest(otherUserId),
            "Nie udało się utworzyć rozmowy.",
            ct);

    public Task<ApiResult<ChatSummaryDto>> CreateGroupChatAsync(
        string name,
        IReadOnlyList<Guid> participantIds,
        CancellationToken ct = default) =>
        PostJsonAsync<CreateGroupChatRequest, ChatSummaryDto>(
            "api/chats/group",
            new CreateGroupChatRequest(name, participantIds),
            "Nie udało się utworzyć grupy.",
            ct);

    public Task<ApiResult<ChatMessagesPageDto>> GetMessagesAsync(
        Guid chatId,
        long? beforeId = null,
        int take = 30,
        CancellationToken ct = default)
    {
        var url = beforeId.HasValue
            ? $"api/chats/{chatId}/messages?beforeId={beforeId.Value}&take={take}"
            : $"api/chats/{chatId}/messages?take={take}";

        return GetJsonAsync<ChatMessagesPageDto>(url, "Nie udało się pobrać wiadomości.", ct);
    }

    public Task<ApiResult<MessageDto>> SendMessageAsync(Guid chatId, string content, CancellationToken ct = default) =>
        PostJsonAsync<SendMessageRequest, MessageDto>(
            $"api/chats/{chatId}/messages",
            new SendMessageRequest(content),
            "Nie udało się wysłać wiadomości.",
            ct);

    private async Task<ApiResult<TResponse>> GetJsonAsync<TResponse>(
        string url,
        string fallbackError,
        CancellationToken ct)
    {
        try
        {
            using var response = await httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ExtractErrorMessageAsync(response, fallbackError, ct);
                return ApiResult<TResponse>.Failure(error);
            }

            var data = await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: ct);
            return data is not null
                ? ApiResult<TResponse>.Success(data)
                : ApiResult<TResponse>.Failure("Serwer zwrócił pustą odpowiedź.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiResult<TResponse>.Failure("Nie można połączyć się z serwerem.");
        }
    }

    private async Task<ApiResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string url,
        TRequest payload,
        string fallbackError,
        CancellationToken ct)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync(url, payload, ct);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ExtractErrorMessageAsync(response, fallbackError, ct);
                return ApiResult<TResponse>.Failure(error);
            }

            var data = await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: ct);
            return data is not null
                ? ApiResult<TResponse>.Success(data)
                : ApiResult<TResponse>.Failure("Serwer zwrócił pustą odpowiedź.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ApiResult<TResponse>.Failure("Nie można połączyć się z serwerem.");
        }
    }

    private static async Task<string> ExtractErrorMessageAsync(
        HttpResponseMessage response,
        string fallbackError,
        CancellationToken ct)
    {
        var raw = (await response.Content.ReadAsStringAsync(ct)).Trim();

        if (!string.IsNullOrWhiteSpace(raw))
        {
            var parsed = TryExtractJsonMessage(raw);
            if (!string.IsNullOrWhiteSpace(parsed))
            {
                return parsed;
            }

            // Jesli API zwrocilo czysty tekst (nie JSON/HTML)
            if (!raw.StartsWith('<'))
            {
                return raw;
            }
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Sesja wygasła lub podano nieprawidłowe dane logowania.",
            HttpStatusCode.Forbidden => "Brak uprawnień do wykonania tej operacji.",
            HttpStatusCode.NotFound => "Nie znaleziono żądanego zasobu.",
            HttpStatusCode.Conflict => "Zasób o podanych danych już istnieje.",
            >= HttpStatusCode.InternalServerError => "Wystąpił błąd serwera. Spróbuj ponownie później.",
            _ => fallbackError
        };
    }

    private static string? TryExtractJsonMessage(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            // TypedResults.BadRequest("tekst") / Conflict("tekst") serializuje sie jako pojedynczy JSON string
            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString();
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString();
                }

                if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                {
                    return message.GetString();
                }

                if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                {
                    return title.GetString();
                }
            }
        }
        catch (JsonException)
        {
            // Odpowiedz nie jest JSON-em
        }

        return null;
    }
}
