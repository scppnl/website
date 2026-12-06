using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>
/// The mail an access request leads to. The request and its decision are stored before attempting delivery.
/// </summary>
internal interface IAccessRequestEmailSender
{
    /// <summary>Tells the requester about a decision.</summary>
    Task<AccessEmailDelivery> SendDecisionAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    /// <summary>Tells the board that there is a new request.</summary>
    Task<AccessEmailDelivery> SendSubmittedAsync(AccessRequestRecord request, CancellationToken cancellationToken);
}
