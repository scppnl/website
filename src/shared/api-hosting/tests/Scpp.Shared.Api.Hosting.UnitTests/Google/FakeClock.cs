namespace Scpp.Shared.Api.Hosting.UnitTests.Google;

public sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset current = now;

    public void Advance(TimeSpan by) => current += by;

    public override DateTimeOffset GetUtcNow() => current;
}
