namespace Scpp.Foundation.Access.Contracts;

/// <summary>Someone who requested or decided on access: the e-mail address and name from their sign-in session.</summary>
public sealed class AccessRequestPersonDto
{
    public required string Email { get; init; }

    /// <summary>Null when the session has no name.</summary>
    public string? Name { get; init; }
}
