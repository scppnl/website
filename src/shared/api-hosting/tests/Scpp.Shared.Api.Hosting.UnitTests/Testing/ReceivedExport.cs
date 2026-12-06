namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

/// <summary>One post to the collector.</summary>
public sealed record ReceivedExport(string? ContentType, string? Authorization, byte[] Body);
