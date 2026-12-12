namespace Scpp.Shared.Firestore.UnitTests;

internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset current = now;

    internal void Advance(TimeSpan by) => current += by;

    public override DateTimeOffset GetUtcNow() => current;
}
