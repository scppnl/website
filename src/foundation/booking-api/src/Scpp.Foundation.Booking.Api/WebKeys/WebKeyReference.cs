using System.Security.Cryptography;

namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>
/// The key reference, used as the external id of the provider's user and share. Bold refuses a share external id that is too long
/// with a 500 "Unknown database error"; the access API's ids of at most <see cref="MaxLength"/> characters are known to work.
/// The suffix only has to differ between the re-issues of one reservation, so six hexadecimal characters are enough.
/// </summary>
internal static class WebKeyReference
{
    internal const int MaxLength = 57;

    private const string Prefix = "scpp-booking:";
    private const int SuffixLength = 6;

    internal static string New(string bookingId) =>
        $"{Prefix}{bookingId}:{RandomNumberGenerator.GetHexString(SuffixLength, lowercase: true)}";
}
