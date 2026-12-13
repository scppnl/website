using System.Text.RegularExpressions;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>
/// The ids of bookings are lowercase UUIDs; anything else cannot name one, and is never sent to Firestore. The pattern ends in <c>\z</c>,
/// not <c>$</c>, which would also accept a final newline.
/// </summary>
internal static partial class BookingIds
{
    internal static bool IsValid(string? id) => id is not null && IdPattern().IsMatch(id);

    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\z")]
    private static partial Regex IdPattern();
}
