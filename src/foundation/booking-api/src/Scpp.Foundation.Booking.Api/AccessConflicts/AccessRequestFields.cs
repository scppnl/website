namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>
/// The contract with the access API: the collection of its requests and the three fields this API reads, which the access API's README
/// documents and a test of each API pins. The query asks for exactly these, so no name, e-mail address or reason is ever sent here.
/// </summary>
internal static class AccessRequestFields
{
    /// <summary>The Firestore collection of access requests. The document id is the request's id.</summary>
    internal const string Collection = "access-requests";

    internal const string Status = "status";

    internal const string Start = "start";

    internal const string End = "end";

    /// <summary>The field mask of the query: the only fields of an access request this API receives.</summary>
    internal static readonly IReadOnlyList<string> Mask = [Status, Start, End];
}
