namespace Scpp.Foundation.Auth.Contracts;

public sealed class SessionResponseDto
{
    public required string Email { get; init; }
    public string? Name { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }

    public required IReadOnlyList<string> Permissions { get; init; }
}
