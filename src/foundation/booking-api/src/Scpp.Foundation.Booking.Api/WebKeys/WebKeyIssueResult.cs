namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>The native WebKey URL, or null when the provider could not issue one.</summary>
internal sealed record WebKeyIssueResult(string? Url);
