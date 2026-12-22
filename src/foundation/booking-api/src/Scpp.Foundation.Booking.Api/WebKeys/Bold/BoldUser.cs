using System.Text.Json;
using System.Text.Json.Serialization;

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
    /// The fields Bold returns that are not modelled here. Only their names are ever read, to log what Bold sends; their values are
    /// never logged. It has a setter, not an init accessor: the source-generated serializer cannot bind an init-only extension data
    /// property.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Other { get; set; }

    /// <summary>
    /// A user is only ours to reuse, and to put a share on, while it is what was made: found by its reference, with the remark of this
    /// reservation, and nobody has linked an account, an e-mail address or a phone number to it or made it a super user since.
    /// </summary>
    internal bool IsTemporaryUserOf(string reference, string bookingId) => MismatchesFor(reference, bookingId).Count == 0;

    /// <summary>The names of the checks of <see cref="IsTemporaryUserOf"/> that this user fails; empty for a temporary user.</summary>
    internal IReadOnlyList<string> MismatchesFor(string reference, string bookingId)
    {
        var failed = new List<string>();
        if (ExternalId != reference) {
            failed.Add("externalId");
        }

        if (Remarks != $"Reservering {bookingId}") {
            failed.Add("remarks");
        }

        if (SuperUser is true) {
            failed.Add("superUser");
        }

        if (!string.IsNullOrEmpty(EmailAddress)) {
            failed.Add("emailAddress");
        }

        if (!string.IsNullOrEmpty(PhoneNumber)) {
            failed.Add("phoneNumber");
        }

        if (Account is { ValueKind: not JsonValueKind.Null }) {
            failed.Add("account");
        }

        return failed;
    }

    /// <summary>The names of the modelled fields that came back with a value, for diagnostics. The values are not read.</summary>
    internal IReadOnlyList<string> PresentFields()
    {
        var present = new List<string>();
        if (ExternalId is not null) {
            present.Add("externalId");
        }

        if (Remarks is not null) {
            present.Add("remarks");
        }

        if (SuperUser is not null) {
            present.Add("superUser");
        }

        if (EmailAddress is not null) {
            present.Add("emailAddress");
        }

        if (PhoneNumber is not null) {
            present.Add("phoneNumber");
        }

        if (Account is { ValueKind: not JsonValueKind.Null }) {
            present.Add("account");
        }

        return present;
    }
}
