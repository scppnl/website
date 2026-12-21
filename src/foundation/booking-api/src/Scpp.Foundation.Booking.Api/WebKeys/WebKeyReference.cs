namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>
/// The key reference, used as the external id of the provider's user and share. It is kept short, within
/// <see cref="MaxLength"/>, a conservative application limit based on the access API's shares that succeeded, not a documented
/// Bold cutoff. The length was not the cause of the production 500 "Unknown database error" on 2026-12-21: that was traced to a
/// device group that does not exist (18913 instead of 1891). Bold accepts the short reference.
/// The suffix only has to differ between the re-issues of one reservation, so six hexadecimal characters are enough; the
/// workflow draws again when a suffix repeats the one of the key it replaces.
/// </summary>
internal static class WebKeyReference
{
    internal const int MaxLength = 57;

    private const string Prefix = "scpp-booking:";

    internal static string New(string bookingId) => New(bookingId, new WebKeySuffixes().Next());

    internal static string New(string bookingId, string suffix) => $"{Prefix}{bookingId}:{suffix}";
}
