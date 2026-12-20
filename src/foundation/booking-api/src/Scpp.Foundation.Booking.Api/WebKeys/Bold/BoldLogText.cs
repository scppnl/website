using System.Globalization;
using System.Net;
using System.Text;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

internal static class BoldLogText
{
    internal const int MaxLength = 4000;

    internal static string Request(string? json) => string.IsNullOrWhiteSpace(json) ? "(none)" : OneLine(json);

    /// <summary>The body of a success is never logged (it can hold names, phone numbers or a key that opens a door).</summary>
    internal static string Response(int? status, string? body) => status switch
    {
        null => "(no response)",
        >= (int)HttpStatusCode.OK and < (int)HttpStatusCode.MultipleChoices => "(not logged: success status)",
        _ => string.IsNullOrWhiteSpace(body) ? "(empty)" : OneLine(body),
    };

    /// <summary>Cloud Run would split a line break into separate entries.</summary>
    private static string OneLine(string text)
    {
        var line = new StringBuilder(Math.Min(text.Length, MaxLength + 1));
        var inRun = false;
        foreach (var character in text.Trim()) {
            if (char.IsControl(character)) {
                if (!inRun) {
                    line.Append(' ');
                }

                inRun = true;
                continue;
            }

            inRun = false;
            line.Append(character);
        }

        return line.Length <= MaxLength
            ? line.ToString()
            : $"{line.ToString(0, MaxLength)}...(truncated, {line.Length.ToString(CultureInfo.InvariantCulture)} characters)";
    }
}
