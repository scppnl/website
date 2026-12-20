using System.Text.Json;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed record BoldShareRecord(long Id, long DeviceId, long UserId, string? ExternalId, JsonElement? Body = null);
