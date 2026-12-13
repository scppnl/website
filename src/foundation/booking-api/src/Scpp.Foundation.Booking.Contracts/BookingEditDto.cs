namespace Scpp.Foundation.Booking.Contracts;

/// <summary>
/// What <c>PUT /bookings/{id}</c> asks for: all details of the booking, which are replaced. The status is not part of it. The same
/// fields as the booking form, validated the same way.
/// </summary>
public sealed class BookingEditDto
{
    public string? Name { get; init; }
    public string? Organisation { get; init; } = "";
    public string? Email { get; init; }
    public string? Phone { get; init; } = "";
    public string? Building { get; init; }
    public string? GroupType { get; init; }
    public DateOnly Date { get; init; }
    public string[]? Dayparts { get; init; }
    public int Guests { get; init; }
    public string? Remarks { get; init; } = "";
}
