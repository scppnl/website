namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>The share can exist without a usable URL, so its id is reported on its own.</summary>
internal sealed record WebKeyIssueResult(string? Url, long? ShareId = null);
