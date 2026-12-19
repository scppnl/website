namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed record WebKeyRequest(string Reference, IReadOnlyList<string> Doors, IReadOnlyList<WebKeyPeriod> Periods);
