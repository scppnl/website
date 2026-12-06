using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>
/// The mail an access request leads to. A message that could not be sent is a <c>false</c>, never an exception: the request and
/// its decision are stored by then and must not be lost over a mail.
/// </summary>
internal interface IAccessRequestEmailSender
{
    /// <summary>Tells the requester the latest decision. True when Gmail accepted the message.</summary>
    Task<bool> SendDecisionAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    /// <summary>Tells the board that there is a new request. True when Gmail accepted the message.</summary>
    Task<bool> SendSubmittedAsync(AccessRequestRecord request, CancellationToken cancellationToken);
}
