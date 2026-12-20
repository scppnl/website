namespace Scpp.Foundation.Booking.Api.Dayparts;

internal sealed record Daypart(string Name, TimeOnly Start, TimeOnly End)
{
    internal DateTimeOffset StartOn(DateOnly day) => VenueTime.At(day, Start);

    internal DateTimeOffset EndOn(DateOnly day) => VenueTime.At(day, End);
}
