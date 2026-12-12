using System.Buffers;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>The bodies of the transaction calls, built by hand, because reflection-based serialization is not available in Native AOT.</summary>
internal static class FirestoreTransactionBody
{
    /// <summary>The body of <c>beginTransaction</c>: no options, which is a read-write transaction.</summary>
    internal static HttpContent Empty()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }

    /// <summary>The body of <c>rollback</c>.</summary>
    internal static HttpContent Of(FirestoreTransaction transaction)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteString("transaction", transaction.Id);
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }

    /// <summary>The body of a <c>runQuery</c> that is part of the transaction: the query body with the transaction added at its root.</summary>
    internal static async Task<HttpContent> InAsync(HttpContent query, FirestoreTransaction transaction, CancellationToken cancellationToken)
    {
        // Bytes, not the stream: a query is read again when it is run again.
        using var body = JsonDocument.Parse(await query.ReadAsByteArrayAsync(cancellationToken));
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            foreach (var property in body.RootElement.EnumerateObject().Where(property => property.Name != "transaction")) {
                property.WriteTo(writer);
            }

            writer.WriteString("transaction", transaction.Id);
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }
}
