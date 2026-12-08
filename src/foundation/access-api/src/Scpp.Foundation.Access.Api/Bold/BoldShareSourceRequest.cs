namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>What a share gives access to: one device.</summary>
internal sealed class BoldShareSourceRequest
{
    public required long DeviceId { get; init; }
}
