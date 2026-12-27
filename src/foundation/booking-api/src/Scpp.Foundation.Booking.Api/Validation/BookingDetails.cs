namespace Scpp.Foundation.Booking.Api.Validation;

internal sealed record BookingDetails(string? Name, string? Email, string? Building, string? GroupType, DateOnly Date, string[]? Dayparts, int Guests)
{
    public required string? Organisation { get; init; }

    public required string? Phone { get; init; }

    public required string? Remarks { get; init; }
}
