using System.Globalization;

namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>The id of a slot document: <c>{yyyy-MM-dd}-{daypart}</c>, for example <c>2027-03-13-ochtend</c>. One document per held daypart.</summary>
internal static class SlotId
{
    internal static string For(DateOnly date, string daypart) =>
        $"{date.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture)}-{daypart}";
}
