namespace ChatBlazor.Contracts.Users;

public sealed record UserDto(Guid Id, string UserName, bool IsOnline);
