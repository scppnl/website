using System.Buffers;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Scpp.Shared.Firestore;

/// <summary>Built by hand because reflection-based serialization is not available in a Native AOT build.</summary>
public static class FirestoreContent
{
    public static HttpContent Fields(Action<FirestoreFieldWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteStartObject("fields");
            write(new FirestoreFieldWriter(writer));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Json(buffer);
    }

    internal static ByteArrayContent Json(ArrayBufferWriter<byte> buffer)
    {
        var content = new ByteArrayContent(buffer.WrittenSpan.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }
}
