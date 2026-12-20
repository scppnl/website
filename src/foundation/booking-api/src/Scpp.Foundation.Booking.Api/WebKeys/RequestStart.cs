namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>When the current request started, for the budget of its WebKey work. Scoped: one per request.</summary>
internal sealed class RequestStart(TimeProvider clock)
{
    internal DateTimeOffset Value { get; private set; } = clock.GetUtcNow();

    /// <summary>Stamps the start as now. The middleware calls this first thing in every request.</summary>
    internal void Begin() => Value = clock.GetUtcNow();
}
