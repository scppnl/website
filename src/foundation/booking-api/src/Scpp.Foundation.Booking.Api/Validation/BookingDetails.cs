namespace Scpp.Foundation.Booking.Api.Validation;

/// <summary>What a reservation says about the rental, whatever asked for it: a form submission, a manager adding one, or an edit.</summary>
internal sealed record BookingDetails(string? Name, string? Email, string? Building, string? GroupType, DateOnly Date, string[]? Dayparts, int Guests);
