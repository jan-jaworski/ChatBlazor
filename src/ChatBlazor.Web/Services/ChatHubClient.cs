using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Hub;
using ChatBlazor.Contracts.Messages;
using Microsoft.AspNetCore.SignalR.Client;

namespace ChatBlazor.Web.Services;

public sealed class ChatHubClient(TokenStore tokenStore, TokenRefreshService refreshService, string apiBaseUrl) : IAsyncDisposable
{
    private readonly string _hubUrl = $"{apiBaseUrl.TrimEnd('/')}/hubs/chat";
    private HubConnection? _connection;

    public event Action<MessageDto>? OnMessageReceived;
    public event Action<Guid, bool>? OnUserStatusChanged;
    public event Action<TypingNotificationDto>? OnTypingReceived;
    public event Action<ChatSummaryDto>? OnChatCreated;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_connection is not null)
        {
            if (_connection.State is HubConnectionState.Connected or HubConnectionState.Connecting or HubConnectionState.Reconnecting)
            {
                return;
            }

            await _connection.StartAsync(ct);
            return;
        }

        _connection = new HubConnectionBuilder()
            .WithUrl(_hubUrl, options =>
            {
                options.AccessTokenProvider = GetValidAccessTokenAsync;
            })
            .WithAutomaticReconnect()
            .Build();

        _connection.On<MessageDto>(ChatHubEvents.ReceiveMessage, message =>
        {
            OnMessageReceived?.Invoke(message);
        });

        _connection.On<Guid, bool>(ChatHubEvents.ReceiveUserStatus, (userId, isOnline) =>
        {
            OnUserStatusChanged?.Invoke(userId, isOnline);
        });

        _connection.On<TypingNotificationDto>(ChatHubEvents.ReceiveTyping, notification =>
        {
            OnTypingReceived?.Invoke(notification);
        });

        _connection.On<ChatSummaryDto>(ChatHubEvents.ReceiveChatCreated, chat =>
        {
            OnChatCreated?.Invoke(chat);
        });

        await _connection.StartAsync(ct);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_connection is null)
        {
            return;
        }

        var conn = _connection;
        _connection = null;

        try
        {
            if (conn.State != HubConnectionState.Disconnected)
            {
                await conn.StopAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Ignorujemy bledy przy rozlaczaniu podczas wylogowania
        }
        finally
        {
            await conn.DisposeAsync();
        }
    }

    public async Task SendTypingAsync(Guid chatId, bool isTyping, CancellationToken ct = default)
    {
        if (_connection?.State != HubConnectionState.Connected)
        {
            return;
        }

        try
        {
            await _connection.InvokeAsync(ChatHubEvents.SendTyping, chatId, isTyping, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Wskaznik pisania jest informacja pomocnicza i nie powinien przerywac pracy UI
        }
    }

    private async Task<string?> GetValidAccessTokenAsync()
    {
        if (tokenStore.HasValidToken)
        {
            return tokenStore.AccessToken;
        }

        var refreshed = await refreshService.TryRefreshAsync();
        return refreshed?.AccessToken ?? tokenStore.AccessToken;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
