namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>What a listed share gives access to: the lists of Bold nest the device or the device group.</summary>
internal sealed class BoldShareSource
{
    public BoldShareIdentifier? Device { get; init; }

    public BoldShareIdentifier? DeviceGroup { get; init; }
}
