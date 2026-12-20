using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>A document that does not have the expected shape is not trusted: it is reported as an unusable answer, so a check that cannot be done never reads as "no conflicts".</summary>
internal static class AccessPeriodDocumentReader
{
    internal static AccessPeriod Read(FirestoreDocument document) => document.Read(request => {
        var fields = request.Fields;
        // The query selects on the status, so a document of another status is not what was asked for.
        var text = FirestoreFieldReader.Text(fields, AccessRequestFields.Status);
        var status = Status(text);

        var start = FirestoreFieldReader.Instant(fields, AccessRequestFields.Start);
        var end = FirestoreFieldReader.Instant(fields, AccessRequestFields.End);
        return request.Id.Length > 0 && start < end
            ? new AccessPeriod(request.Id, status, start, end)
            : throw new FormatException("The access request does not have a period.");
    });

    private static AccessConflictStatus Status(string text) => text switch
    {
        "pending" => AccessConflictStatus.Pending,
        "approved" => AccessConflictStatus.Approved,
        _ => throw new FormatException("The access request does not have a status that was asked for."),
    };

    internal static string Wire(AccessConflictStatus status) => status == AccessConflictStatus.Pending ? "pending" : "approved";
}
