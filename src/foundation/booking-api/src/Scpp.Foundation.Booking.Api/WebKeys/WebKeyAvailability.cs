namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>The one provider that is registered, if any, and whether the configuration switches WebKeys on.</summary>
internal sealed class WebKeyAvailability(IEnumerable<IBookingWebKeyProvider> providers, IConfiguration config)
{
    internal IBookingWebKeyProvider? Provider { get; } = providers.SingleOrDefault();

    internal bool Enabled => Provider is not null && bool.TryParse(config["Booking:WebKeys:Enabled"], out var enabled) && enabled;
}
