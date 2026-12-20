using System.Text;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The name of a renter as Bold takes it. Dutch prefixes stay with the surname: "Jan de Vries" is "Jan" and "de Vries".</summary>
internal sealed record BoldUserName(string FirstName, string? LastName)
{
    internal const int MaxLength = 100;

    private const string Unknown = "Huurder";

    internal static BoldUserName From(string? name)
    {
        var clean = Clean(name);
        var space = clean.IndexOf(' ');
        var first = space < 0 ? clean : clean[..space];
        var last = space < 0 ? "" : clean[(space + 1)..];
        return new(first.Length == 0 ? Unknown : Cut(first), last.Length == 0 ? null : Cut(last));
    }

    /// <summary>White space of any kind becomes one space, other control and format characters go, and the ends are trimmed.</summary>
    private static string Clean(string? name)
    {
        var text = new StringBuilder(name?.Length ?? 0);
        foreach (var character in name ?? "") {
            if (char.IsWhiteSpace(character)) {
                if (text.Length > 0 && text[^1] != ' ') {
                    text.Append(' ');
                }

                continue;
            }

            if (!char.IsControl(character) && char.GetUnicodeCategory(character) != System.Globalization.UnicodeCategory.Format) {
                text.Append(character);
            }
        }

        return text.ToString().Trim();
    }

    private static string Cut(string text)
    {
        if (text.Length <= MaxLength) {
            return text;
        }

        // Never end in half of a surrogate pair.
        var length = char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return text[..length].TrimEnd();
    }
}
