namespace ChatBlazor.Api.Features.Chats;

// Deterministyczny klucz dla czatu 1-na-1 niezalezny od kolejnosci wywolan (uzywany w CreateDirectChat i testach)
internal static class DirectKeyHelper
{
    public static string Build(Guid userA, Guid userB)
    {
        var a = userA.ToString("D");
        var b = userB.ToString("D");

        return string.CompareOrdinal(a, b) < 0
            ? $"{a}:{b}"
            : $"{b}:{a}";
    }
}
