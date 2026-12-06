namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>A request as read from Firestore, with the version of the document it was read at.</summary>
/// <param name="Request">The request.</param>
/// <param name="UpdateTime">
/// Firestore's <c>updateTime</c> of the document. A change is written only if the document still has this version, so two
/// managers deciding at the same moment cannot overwrite each other.
/// </param>
internal sealed record StoredAccessRequest(AccessRequestRecord Request, string UpdateTime);
