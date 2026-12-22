using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>The request and its decision are stored before attempting delivery.</summary>
internal interface IAccessRequestEmailSender
{
    Task<AccessEmailDelivery> SendDecisionAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    Task<AccessEmailDelivery> SendSubmittedAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    Task<AccessEmailDelivery> SendApprovedAutomaticallyAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    Task<AccessEmailDelivery> SendLockAccessFailedAsync(AccessRequestRecord request, CancellationToken cancellationToken);
}
