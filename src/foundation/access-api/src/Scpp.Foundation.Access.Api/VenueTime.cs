namespace Scpp.Foundation.Access.Api;

/// <summary>The time zone of the venue, where the doors are and where members read the time: Amsterdam, whatever the server's zone.</summary>
internal static class VenueTime
{
    internal static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
}
