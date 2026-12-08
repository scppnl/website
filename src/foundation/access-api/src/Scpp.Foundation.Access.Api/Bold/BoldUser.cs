namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>A user as <c>GET /v2/users</c> lists it; only what the lookup needs.</summary>
internal sealed class BoldUser
{
    public long Id { get; init; }

    /// <summary>Missing for a user who has only a phone number.</summary>
    public string? EmailAddress { get; init; }
}
