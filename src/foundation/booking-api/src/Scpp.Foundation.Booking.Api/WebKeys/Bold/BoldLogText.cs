using System.Globalization;
using System.Net;
using System.Text;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The text of a request and an answer as one line of a log: whole, on one line, and not longer than <see cref="MaxLength"/>.</summary>
internal static class BoldLogText
{
    /// <summary>The longest text that is logged; anything longer is cut, with a note of how long it was.</summary>
    internal const int MaxLength = 4000;

    /// <summary>The JSON a request was sent with; a call without a body has none.</summary>
    internal static string Request(string? json) => string.IsNullOrWhiteSpace(json) ? "(none)" : OneLine(json);

    /// <summary>
    /// What Bold answered. The body of a success is never logged (it can hold names, phone numbers or a key that opens a door), and a
    /// call without an answer has none.
    /// </summary>
    internal static string Response(int? status, string? body) => status switch
    {
        null => "(no response)",
        >= (int)HttpStatusCode.OK and < (int)HttpStatusCode.MultipleChoices => "(not logged: success status)",
        _ => string.IsNullOrWhiteSpace(body) ? "(empty)" : OneLine(body),
    };

    /// <summary>
    /// The text on one line (Cloud Run would split a line break into separate entries): every run of control characters, which
    /// includes line breaks and tabs, becomes one space.
    /// </summary>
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
