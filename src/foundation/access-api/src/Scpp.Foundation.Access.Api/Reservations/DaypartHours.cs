namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The booking API writes these hours into its slot documents.</summary>
internal sealed record DaypartHours(TimeOnly Start, TimeOnly End);
