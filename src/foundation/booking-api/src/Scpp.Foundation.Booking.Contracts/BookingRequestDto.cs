namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingRequestDto
{
    public string? TurnstileToken { get; init; }

    /// <summary>It becomes the booking's id, so a retry never stores a second booking.</summary>
    public string? SubmissionId { get; init; }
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

    /// <summary>The booking form never sends it, and a request without a manager's token that does is refused.</summary>
    public BookingStatus? Status { get; init; }
}
