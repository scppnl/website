namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>What the receiver may do besides opening the lock from the app. Every one is false: the API grants none of it.</summary>
internal sealed class BoldSharePermissions
{
    public bool Administrate { get; init; }
    public bool RemoteActivate { get; init; }
    public bool AssignKeyfob { get; init; }
    public bool SetPinCode { get; init; }
}
