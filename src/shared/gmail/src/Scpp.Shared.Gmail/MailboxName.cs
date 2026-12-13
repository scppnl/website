namespace Scpp.Shared.Gmail;

/// <summary>
/// The name mail programs show for a sender. Only plain printable ASCII without quotes or backslashes is allowed, so the name is
/// written as a quoted string with no escaping and no encoding, and nothing in it can end or add a header.
/// </summary>
public static class MailboxName
{
    private const int MaxLength = 64;

    public static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= MaxLength && value == value.Trim(' ') &&
        value.All(character => character is >= ' ' and <= '~' && character is not '"' and not '\\');
}
