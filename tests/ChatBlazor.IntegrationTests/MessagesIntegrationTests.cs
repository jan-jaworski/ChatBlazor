using System.Net;
using System.Net.Http.Json;
using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Messages;

namespace ChatBlazor.IntegrationTests;

[Collection(ApiIntegrationCollection.Name)]
public sealed class MessagesIntegrationTests(ApiTestFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SendMessages_AndCursorPagination_ReturnsPagesInChronologicalOrder()
    {
        using var anonClient = fixture.CreateHttpsClient();
        var alice = await fixture.RegisterUserAsync(anonClient, "alice", "alice@example.com");
        var bob = await fixture.RegisterUserAsync(anonClient, "bob", "bob@example.com");

        using var aliceClient = fixture.CreateAuthenticatedClient(alice.AccessToken);

        var chatResponse = await aliceClient.PostAsJsonAsync("/api/chats/direct", new CreateDirectChatRequest(bob.User.Id));
        chatResponse.EnsureSuccessStatusCode();
        var chat = await chatResponse.Content.ReadFromJsonAsync<ChatSummaryDto>();
        Assert.NotNull(chat);

        for (var i = 1; i <= 5; i++)
        {
            var sendResponse = await aliceClient.PostAsJsonAsync(
                $"/api/chats/{chat.Id}/messages",
                new SendMessageRequest($"Wiadomosc {i}"));
            Assert.Equal(HttpStatusCode.Created, sendResponse.StatusCode);
        }

        // Pierwsza strona: 2 najnowsze wiadomosci (4 i 5), HasMore = true
        var firstPage = await aliceClient.GetFromJsonAsync<ChatMessagesPageDto>($"/api/chats/{chat.Id}/messages?take=2");
        Assert.NotNull(firstPage);
        Assert.True(firstPage.HasMore);
        Assert.NotNull(firstPage.NextBeforeId);
        Assert.Equal(["Wiadomosc 4", "Wiadomosc 5"], firstPage.Messages.Select(m => m.Content).ToArray());

        // Druga strona przed NextBeforeId: wiadomosci 2 i 3, HasMore = true
        var secondPage = await aliceClient.GetFromJsonAsync<ChatMessagesPageDto>(
            $"/api/chats/{chat.Id}/messages?beforeId={firstPage.NextBeforeId}&take=2");
        Assert.NotNull(secondPage);
        Assert.True(secondPage.HasMore);
        Assert.NotNull(secondPage.NextBeforeId);
        Assert.Equal(["Wiadomosc 2", "Wiadomosc 3"], secondPage.Messages.Select(m => m.Content).ToArray());

        // Trzecia strona: ostatnia najstarsza wiadomosc (1), HasMore = false
        var thirdPage = await aliceClient.GetFromJsonAsync<ChatMessagesPageDto>(
            $"/api/chats/{chat.Id}/messages?beforeId={secondPage.NextBeforeId}&take=2");
        Assert.NotNull(thirdPage);
        Assert.False(thirdPage.HasMore);
        Assert.Null(thirdPage.NextBeforeId);
        Assert.Equal(["Wiadomosc 1"], thirdPage.Messages.Select(m => m.Content).ToArray());
    }

    [Fact]
    public async Task NonParticipant_GetsForbidden_OnGetAndPostMessages()
    {
        using var anonClient = fixture.CreateHttpsClient();
        var alice = await fixture.RegisterUserAsync(anonClient, "alice", "alice@example.com");
        var bob = await fixture.RegisterUserAsync(anonClient, "bob", "bob@example.com");
        var intruder = await fixture.RegisterUserAsync(anonClient, "intruder", "intruder@example.com");

        using var aliceClient = fixture.CreateAuthenticatedClient(alice.AccessToken);
        using var intruderClient = fixture.CreateAuthenticatedClient(intruder.AccessToken);

        var chatResponse = await aliceClient.PostAsJsonAsync("/api/chats/direct", new CreateDirectChatRequest(bob.User.Id));
        chatResponse.EnsureSuccessStatusCode();
        var chat = await chatResponse.Content.ReadFromJsonAsync<ChatSummaryDto>();
        Assert.NotNull(chat);

        var getResponse = await intruderClient.GetAsync($"/api/chats/{chat.Id}/messages");
        Assert.Equal(HttpStatusCode.Forbidden, getResponse.StatusCode);

        var postResponse = await intruderClient.PostAsJsonAsync(
            $"/api/chats/{chat.Id}/messages",
            new SendMessageRequest("Nieautoryzowana wiadomosc"));
        Assert.Equal(HttpStatusCode.Forbidden, postResponse.StatusCode);
    }
}
