namespace Scpp.Foundation.Booking.Api.Validation;

internal sealed record BookingDetails(string? Name, string? Email, string? Building, string? GroupType, DateOnly Date, string[]? Dayparts, int Guests);
