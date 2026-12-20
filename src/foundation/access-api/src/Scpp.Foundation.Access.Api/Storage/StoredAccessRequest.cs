namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>A change is written only if the document still has the version it was read at, so two managers deciding at the same moment cannot overwrite each other.</summary>
internal sealed record StoredAccessRequest(AccessRequestRecord Request, string UpdateTime);
