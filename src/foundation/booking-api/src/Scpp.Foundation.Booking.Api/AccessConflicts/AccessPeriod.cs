using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// The part of an access request the booking API reads: its id, its status and when the access is. Nothing about who asked or why is
/// read, so nothing of it can leak into an answer.
/// </summary>
/// <param name="RequestId">The id of the access request.</param>
/// <param name="Status">Pending or approved: the requests that give, or may give, access.</param>
/// <param name="Start">When the access starts.</param>
/// <param name="End">When the access ends.</param>
internal sealed record AccessPeriod(string RequestId, AccessConflictStatus Status, DateTimeOffset Start, DateTimeOffset End);
