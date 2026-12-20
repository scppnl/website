using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>Nothing about who asked or why is read, so nothing of it can leak into an answer.</summary>
internal sealed record AccessPeriod(string RequestId, AccessConflictStatus Status, DateTimeOffset Start, DateTimeOffset End);
