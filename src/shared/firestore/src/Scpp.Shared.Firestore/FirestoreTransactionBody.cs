using System.Buffers;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>Built by hand because reflection-based serialization is not available in Native AOT.</summary>
internal static class FirestoreTransactionBody
{
    internal static HttpContent Empty()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }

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
