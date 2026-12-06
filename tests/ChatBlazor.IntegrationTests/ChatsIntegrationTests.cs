using System.Net;
using System.Net.Http.Json;
using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Messages;
using ChatBlazor.Contracts.Users;

namespace ChatBlazor.IntegrationTests;

[Collection(ApiIntegrationCollection.Name)]
public sealed class ChatsIntegrationTests(ApiTestFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SearchUsers_ExcludesCurrentUser()
    {
        using var anonClient = fixture.CreateHttpsClient();
        var alice = await fixture.RegisterUserAsync(anonClient, "alice_dev", "alice@example.com");
        var bob = await fixture.RegisterUserAsync(anonClient, "bob_dev", "bob@example.com");

        using var aliceClient = fixture.CreateAuthenticatedClient(alice.AccessToken);

        var users = await aliceClient.GetFromJsonAsync<List<UserDto>>("/api/users?q=dev");

        Assert.NotNull(users);
        Assert.Single(users);
        Assert.Equal(bob.User.Id, users[0].Id);
        Assert.DoesNotContain(users, u => u.Id == alice.User.Id);
    }

    [Fact]
    public async Task CreateDirectChat_IsIdempotentOnRepeat()
    {
        using var anonClient = fixture.CreateHttpsClient();
        var alice = await fixture.RegisterUserAsync(anonClient, "alice", "alice@example.com");
        var bob = await fixture.RegisterUserAsync(anonClient, "bob", "bob@example.com");

        using var aliceClient = fixture.CreateAuthenticatedClient(alice.AccessToken);
        using var bobClient = fixture.CreateAuthenticatedClient(bob.AccessToken);

        var firstResponse = await aliceClient.PostAsJsonAsync("/api/chats/direct", new CreateDirectChatRequest(bob.User.Id));
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstChat = await firstResponse.Content.ReadFromJsonAsync<ChatSummaryDto>();

        var secondResponse = await bobClient.PostAsJsonAsync("/api/chats/direct", new CreateDirectChatRequest(alice.User.Id));
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondChat = await secondResponse.Content.ReadFromJsonAsync<ChatSummaryDto>();

        Assert.NotNull(firstChat);
        Assert.NotNull(secondChat);
        Assert.Equal(firstChat.Id, secondChat.Id);
        Assert.False(firstChat.IsGroup);
    }

    [Fact]
    public async Task CreateGroupChat_AndGetChats_ReturnsLastMessage()
    {
        using var anonClient = fixture.CreateHttpsClient();
        var alice = await fixture.RegisterUserAsync(anonClient, "alice", "alice@example.com");
        var bob = await fixture.RegisterUserAsync(anonClient, "bob", "bob@example.com");
        var carol = await fixture.RegisterUserAsync(anonClient, "carol", "carol@example.com");

        using var aliceClient = fixture.CreateAuthenticatedClient(alice.AccessToken);

        var groupResponse = await aliceClient.PostAsJsonAsync(
            "/api/chats/group",
            new CreateGroupChatRequest("Zespol Projektowy", [bob.User.Id, carol.User.Id]));

        Assert.Equal(HttpStatusCode.Created, groupResponse.StatusCode);
        var createdGroup = await groupResponse.Content.ReadFromJsonAsync<ChatSummaryDto>();
        Assert.NotNull(createdGroup);
        Assert.True(createdGroup.IsGroup);
        Assert.Equal("Zespol Projektowy", createdGroup.DisplayName);
        Assert.Equal(3, createdGroup.Participants.Count);

        // Wysylamy dwie wiadomosci — GET /api/chats powinien zwrocic ostatnia
        var msg1 = await aliceClient.PostAsJsonAsync($"/api/chats/{createdGroup.Id}/messages", new SendMessageRequest("Pierwsza"));
        Assert.Equal(HttpStatusCode.Created, msg1.StatusCode);

        var msg2 = await aliceClient.PostAsJsonAsync($"/api/chats/{createdGroup.Id}/messages", new SendMessageRequest("Ostatnia wiadomosc"));
        Assert.Equal(HttpStatusCode.Created, msg2.StatusCode);

        var chats = await aliceClient.GetFromJsonAsync<List<ChatSummaryDto>>("/api/chats");
        Assert.NotNull(chats);
        var groupSummary = Assert.Single(chats);
        Assert.Equal(createdGroup.Id, groupSummary.Id);
        Assert.Equal("Ostatnia wiadomosc", groupSummary.LastMessageContent);
        Assert.NotNull(groupSummary.LastMessageAt);
    }
}
