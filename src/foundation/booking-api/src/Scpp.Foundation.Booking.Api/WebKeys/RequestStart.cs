namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class RequestStart(TimeProvider clock)
{
    internal DateTimeOffset Value { get; private set; } = clock.GetUtcNow();

    internal void Begin() => Value = clock.GetUtcNow();
}
