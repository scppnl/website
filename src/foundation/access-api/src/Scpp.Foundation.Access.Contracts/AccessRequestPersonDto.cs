namespace Scpp.Foundation.Access.Contracts;

public sealed class AccessRequestPersonDto
{
    public required string Email { get; init; }

    public string? Name { get; init; }
}
