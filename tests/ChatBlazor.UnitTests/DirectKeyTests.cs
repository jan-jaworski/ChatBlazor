using ChatBlazor.Api.Features.Chats;

namespace ChatBlazor.UnitTests;

public sealed class DirectKeyTests
{
    [Fact]
    public void Build_IsSymmetricRegardlessOfArgumentOrder()
    {
        var userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var userB = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var keyAB = DirectKeyHelper.Build(userA, userB);
        var keyBA = DirectKeyHelper.Build(userB, userA);

        Assert.Equal(keyAB, keyBA);
    }

    [Fact]
    public void Build_DifferentPairsProduceDistinctKeys()
    {
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var userC = Guid.NewGuid();

        var keyAB = DirectKeyHelper.Build(userA, userB);
        var keyAC = DirectKeyHelper.Build(userA, userC);
        var keyBC = DirectKeyHelper.Build(userB, userC);

        Assert.NotEqual(keyAB, keyAC);
        Assert.NotEqual(keyAB, keyBC);
        Assert.NotEqual(keyAC, keyBC);
    }
}
