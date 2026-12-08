using System.Text.Json;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A share the stand-in for Bold holds. Shares made by the API keep the body they were made with.</summary>
internal sealed record BoldShareRecord(long Id, long DeviceId, long UserId, string? ExternalId, JsonElement? Body = null);
