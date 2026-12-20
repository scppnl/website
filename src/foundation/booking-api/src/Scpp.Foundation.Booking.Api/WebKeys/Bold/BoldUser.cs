using System.Text.Json;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>A listed user. Only what shows whether it is still the temporary user of a reservation is read; the name is not.</summary>
internal sealed class BoldUser
{
    public long Id { get; init; }

    /// <summary>Missing on users made elsewhere.</summary>
    public string? ExternalId { get; init; }

    /// <summary>The Bold account of a person who accepted an invitation: a temporary user has none.</summary>
    public JsonElement? Account { get; init; }

    public string? EmailAddress { get; init; }

    public string? PhoneNumber { get; init; }

    public bool? SuperUser { get; init; }

    public string? Remarks { get; init; }

    /// <summary>
    /// A user is only ours to reuse, and to put a share on, while it is what was made: found by its reference, with the remark of this
    /// reservation, and nobody has linked an account, an e-mail address or a phone number to it or made it a super user since.
    /// </summary>
    internal bool IsTemporaryUserOf(string reference, string bookingId) =>
        ExternalId == reference && Remarks == $"Reservering {bookingId}" && SuperUser is not true &&
        string.IsNullOrEmpty(EmailAddress) && string.IsNullOrEmpty(PhoneNumber) &&
        Account is not { ValueKind: not JsonValueKind.Null };
}
