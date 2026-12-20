namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

public sealed record ReceivedExport(string? ContentType, string? Authorization, byte[] Body);
