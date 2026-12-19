namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed record WebKeyIssueResult(string? Url)
{
    public bool RequiresReview { get; init; }
}
