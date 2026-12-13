namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The hours of a daypart in Amsterdam, which the booking API writes into its slot documents.</summary>
/// <param name="Start">When the daypart starts.</param>
/// <param name="End">When the daypart ends.</param>
internal sealed record DaypartHours(TimeOnly Start, TimeOnly End);
