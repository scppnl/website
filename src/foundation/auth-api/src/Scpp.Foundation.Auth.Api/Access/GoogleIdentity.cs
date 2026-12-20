namespace Scpp.Foundation.Auth.Api.Access;

internal sealed class GoogleIdentity
{
    public required string Subject { get; init; }
    public required string Email { get; init; }
    public required bool EmailVerified { get; init; }
    public string? HostedDomain { get; init; }
    public string? Name { get; init; }
}
