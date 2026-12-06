using System.Net.Mail;

namespace Scpp.Shared.Gmail;

/// <summary>A single plain mailbox address, the only kind that is allowed into a header.</summary>
public static class MailboxAddress
{
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 254 &&
        !value.Any(character => char.IsControl(character) || char.IsWhiteSpace(character)) &&
        MailAddress.TryCreate(value, out var address) && address.DisplayName.Length == 0 &&
        address.Address == value;
}
