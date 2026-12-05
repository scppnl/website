namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>How long a request is kept: until three months after the period it asked for has ended.</summary>
internal static class AccessRequestRetention
{
    internal const int Months = 3;

    /// <summary>The <c>expiresAt</c> of the document; Firestore's time-to-live policy deletes it some time after that.</summary>
    internal static DateTimeOffset ExpiresAt(DateTimeOffset end) => end.AddMonths(Months);
}
