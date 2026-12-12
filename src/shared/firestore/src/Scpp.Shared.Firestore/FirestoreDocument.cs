using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>A document as Firestore's REST API answers with it.</summary>
/// <param name="Id">The last segment of the document's name.</param>
/// <param name="UpdateTime">Firestore's <c>updateTime</c>: the version a later change names as its precondition.</param>
/// <param name="Fields">The <c>fields</c> object, with every value wrapped in its type (<c>stringValue</c>, ...).</param>
public sealed record FirestoreDocument(string Id, string UpdateTime, JsonElement Fields)
{
    /// <summary>
    /// Reads the document into your own type. A document that does not have the shape the reader expects is not trusted:
    /// it is reported as an unusable answer, not guessed at.
    /// </summary>
    public T Read<T>(Func<FirestoreDocument, T> reader)
    {
        try {
            return reader(this);
        } catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException) {
            throw new FirestoreException("invalid-response", exception);
        }
    }

    internal static FirestoreDocument Parse(JsonElement document)
    {
        try {
            var name = document.GetProperty("name").GetString()!;
            var updateTime = document.GetProperty("updateTime").GetString();
            if (string.IsNullOrEmpty(updateTime)) {
                throw new FirestoreException("invalid-response");
            }

            // The fields may be absent for a document without any; the clone outlives the JsonDocument it came from.
            var fields = document.TryGetProperty("fields", out var found) ? found.Clone() : default;
            return new(name[(name.LastIndexOf('/') + 1)..], updateTime, fields);
        } catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException) {
            throw new FirestoreException("invalid-response", exception);
        }
    }
}
