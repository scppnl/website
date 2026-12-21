namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>
/// The key reference, used as the external id of the provider's user and share. Bold returned a 500 "Unknown database error" for
/// the previous 82 character references and the length is suspected to have contributed; <see cref="MaxLength"/> is a
/// conservative application limit based on the access API's shares that succeeded, not a documented Bold cutoff.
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
