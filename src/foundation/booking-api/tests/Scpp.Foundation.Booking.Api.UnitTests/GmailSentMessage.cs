using System.Text;
using System.Text.Json;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Reads the plain text body of the message in the body of a recorded Gmail <c>messages/send</c> request.</summary>
internal static class GmailSentMessage
{
    internal static string Text(string requestBody)
    {
        using var json = JsonDocument.Parse(requestBody);
        var raw = json.RootElement.GetProperty("raw").GetString()!.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(raw.PadRight((raw.Length + 3) / 4 * 4, '=')));
        return Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n", 2)[1]));
    }
}
