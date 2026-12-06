namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed class FixedAccessClock(DateTimeOffset now) : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
