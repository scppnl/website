namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>How a conditional update ended, with the version of the document it left behind when it was written.</summary>
/// <param name="Result">What became of the update.</param>
/// <param name="UpdateTime">Firestore's <c>updateTime</c> after the write; null unless <paramref name="Result"/> is <see cref="AccessRequestUpdateResult.Updated"/>.</param>
internal sealed record AccessRequestUpdate(AccessRequestUpdateResult Result, string? UpdateTime);
