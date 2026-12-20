namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>
/// How long the WebKey part of a booking call may take, so that the call answers within <see cref="Request"/> and a slow Bold ends
/// in an answer of this API and not in Cloud Run giving up on the request. When time runs out the change stays saved and the key is
/// marked failed, for a manager to handle.
/// </summary>
/// <param name="Request">The whole booking call.</param>
/// <param name="WebKeyCutoff">When, counted from the start of the call, issuing or revoking a key must be done: later it counts as failed.</param>
/// <param name="MailMinimum">The least time that must be left in the call to start mailing the renter; with less the mail stays pending.</param>
internal sealed record WebKeyBudgets(TimeSpan Request, TimeSpan WebKeyCutoff, TimeSpan MailMinimum)
{
    internal static WebKeyBudgets Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(6));
}
