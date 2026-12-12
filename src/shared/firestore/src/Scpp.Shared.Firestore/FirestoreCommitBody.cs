using System.Buffers;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>Builds the body of a <c>documents:commit</c> call, by hand, because reflection-based serialization is not available in Native AOT.</summary>
internal static class FirestoreCommitBody
{
    internal static async Task<HttpContent> BuildAsync(string documentsPath, IReadOnlyList<FirestoreWrite> writes, CancellationToken cancellationToken)
    {
        // The resource names do not start with the API version that DocumentsPath carries.
        var root = documentsPath[(documentsPath.IndexOf('/') + 1)..];
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartArray("writes");
            foreach (var write in writes) {
                await WriteAsync(writer, root, write, cancellationToken);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return FirestoreContent.Json(buffer);
    }

    private static async Task WriteAsync(Utf8JsonWriter writer, string root, FirestoreWrite write, CancellationToken cancellationToken)
    {
        var name = $"{root}/{Uri.EscapeDataString(write.Collection)}/{Uri.EscapeDataString(write.Id)}";
        writer.WriteStartObject();
        if (write.Fields is null) {
            writer.WriteString("delete", name);
        } else {
            writer.WriteStartObject("update");
            writer.WriteString("name", name);
            await CopyFieldsAsync(writer, write.Fields, cancellationToken);
            writer.WriteEndObject();
            WriteMask(writer, write.FieldPaths);
        }

        WritePrecondition(writer, write.Precondition);
        writer.WriteEndObject();
    }

    private static void WriteMask(Utf8JsonWriter writer, IReadOnlyList<string> fieldPaths)
    {
        if (fieldPaths.Count == 0) {
            return;
        }

        writer.WriteStartObject("updateMask");
        writer.WriteStartArray("fieldPaths");
        foreach (var path in fieldPaths) {
            writer.WriteStringValue(path);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WritePrecondition(Utf8JsonWriter writer, FirestorePrecondition precondition)
    {
        writer.WriteStartObject("currentDocument");
        if (precondition.Exists is { } exists) {
            writer.WriteBoolean("exists", exists);
        } else {
            writer.WriteString("updateTime", precondition.UpdateTime);
        }

        writer.WriteEndObject();
    }

    /// <summary>Copies the <c>fields</c> of a body made with <see cref="FirestoreContent.Fields"/>.</summary>
    private static async Task CopyFieldsAsync(Utf8JsonWriter writer, HttpContent content, CancellationToken cancellationToken)
    {
        using var body = await JsonDocument.ParseAsync(await content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        writer.WritePropertyName("fields");
        body.RootElement.GetProperty("fields").WriteTo(writer);
    }
}
