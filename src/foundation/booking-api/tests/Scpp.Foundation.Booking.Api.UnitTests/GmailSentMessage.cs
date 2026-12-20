using System.Text;
using System.Text.Json;

namespace Scpp.Foundation.Booking.Api.UnitTests;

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
