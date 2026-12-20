namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// The receiver's own settings for a share, which Bold's <c>POST /v2/shares</c> requires. <see cref="Notifications"/> is whether the
/// receiver is notified about the use of the lock; it is off. Telling the member that they were given access is
/// <see cref="BoldCreateShareRequest.SendNotifications"/>, a separate setting.
/// </summary>
internal sealed class BoldPersonalSettings
{
    public bool Notifications { get; init; }
}
