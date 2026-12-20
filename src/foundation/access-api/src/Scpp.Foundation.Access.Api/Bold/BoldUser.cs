namespace Scpp.Foundation.Access.Api.Bold;

internal sealed class BoldUser
{
    public long Id { get; init; }

    /// <summary>Missing for a user who has only a phone number.</summary>
    public string? EmailAddress { get; init; }
}
