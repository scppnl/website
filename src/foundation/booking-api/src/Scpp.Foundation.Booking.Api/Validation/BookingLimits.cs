namespace Scpp.Foundation.Booking.Api.Validation;

/// <summary>The website checks the same field limits.</summary>
internal static class BookingLimits
{
    internal const int NameLength = 200;
    internal const int OrganisationLength = 200;
    internal const int PhoneLength = 50;
    internal const int RemarksLength = 2000;

    /// <summary>A booking with every field at its limit stays well under this, even with every character JSON-escaped.</summary>
    internal const int RequestBodyBytes = 32 * 1024;
}
