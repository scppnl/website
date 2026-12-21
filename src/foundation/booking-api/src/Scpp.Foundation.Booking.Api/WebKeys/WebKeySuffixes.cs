using System.Security.Cryptography;

namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>The random part of a key reference. Not sealed, so that tests can supply the values.</summary>
internal class WebKeySuffixes
{
    internal const int Length = 6;

    internal virtual string Next() => RandomNumberGenerator.GetHexString(Length, lowercase: true);
}
