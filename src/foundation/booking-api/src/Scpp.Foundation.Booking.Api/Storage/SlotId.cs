using System.Globalization;

namespace Scpp.Foundation.Booking.Api.Storage;

internal static class SlotId
{
    internal static string For(DateOnly date, string daypart) =>
        $"{date.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture)}-{daypart}";
}
