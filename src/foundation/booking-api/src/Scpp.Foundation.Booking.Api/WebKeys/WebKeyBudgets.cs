namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>A slow Bold must end in an answer of this API, not in Cloud Run giving up on the request.</summary>
/// <param name="Request">The whole booking call.</param>
/// <param name="WebKeyCutoff">Counted from the start of the call: later issuing or revoking counts as failed.</param>
/// <param name="MailMinimum">With less time left before the mail must be done the mail stays pending.</param>
/// <param name="FinalizationReserve">Left at the end of the call to save the outcome and build the answer.</param>
internal sealed record WebKeyBudgets(TimeSpan Request, TimeSpan WebKeyCutoff, TimeSpan MailMinimum, TimeSpan FinalizationReserve)
{
    internal static WebKeyBudgets Default { get; } =
        new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8));
}
