namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>A daypart that is held. It says nothing about who holds it.</summary>
internal sealed record TakenDaypart(DateOnly Date, string Daypart);
