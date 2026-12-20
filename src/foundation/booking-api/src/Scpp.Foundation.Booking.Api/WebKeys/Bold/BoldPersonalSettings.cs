namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Bold's <c>POST /v2/shares</c> requires them. Telling the member that they were given access is <see cref="BoldCreateShareRequest.SendNotifications"/>, a separate setting.</summary>
internal sealed class BoldPersonalSettings
{
    public bool Notifications { get; init; }
}
