using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>A listed user. Only what shows whether it is still the temporary user of a reservation is read; the name is not.</summary>
internal sealed class BoldUser
{
    public long Id { get; init; }

    /// <summary>Missing on users made elsewhere.</summary>
    public string? ExternalId { get; init; }

    /// <summary>
    /// Bold gives every user an account object with only an <c>id</c>, a temporary user too. The account of a person also carries
    /// a name. A field that was left out stays <see cref="JsonValueKind.Undefined"/>, an explicit <c>null</c> is
    /// <see cref="JsonValueKind.Null"/>.
    /// </summary>
    public JsonElement Account { get; init; }

    /// <summary>
    /// The invitation of a user that no person has accepted yet. It holds the invite token and URL, which let someone link a Bold
    /// account to the user, so its contents are never logged or kept: only its <see cref="JsonElement.ValueKind"/> and
    /// <c>isExpired</c> are read. Bold clears it, to null, once a person accepts it. Left out stays
    /// <see cref="JsonValueKind.Undefined"/>, an explicit <c>null</c> is <see cref="JsonValueKind.Null"/>.
    /// </summary>
    public JsonElement Invitation { get; init; }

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
    /// reservation, and nobody has linked a person to it since. A person is linked when its account carries a first or last name, or
    /// when its invitation is no longer an outstanding one (only an invitation object is: Bold clears it, to null, once a person
    /// accepts it), or when an e-mail address or a phone number was added or it was made a super user. An account with only an id
    /// does not count, and neither does an invitation that has expired. A type Bold is not known to send, such as a boolean or a
    /// string for the account or the invitation, is treated as a person: the user is never deleted or reused.
    /// </summary>
    internal bool IsTemporaryUserOf(string reference, string bookingId) => MismatchesFor(reference, bookingId).Count == 0;

    /// <summary>
    /// The account shows a person: an object with a first or last name, or a type that is none of null, missing or an object. The
    /// id-only account of a temporary user does not, and neither does a null or missing one.
    /// </summary>
    private bool AccountShowsAPerson =>
        Account.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.Object) || HasNamedAccount;

    /// <summary>The account is an object with a first or last name.</summary>
    private bool HasNamedAccount =>
        Account.ValueKind is JsonValueKind.Object && (HasText(Account, "firstName") || HasText(Account, "lastName"));

    /// <summary>
    /// The invitation of a user that no person accepted is an object, expired or not. Anything else (null or missing once a person
    /// accepted it, or a type that is not expected) is not.
    /// </summary>
    private bool HasOpenInvitation => Invitation.ValueKind is JsonValueKind.Object;

    private static bool HasText(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String && value.GetString() is { Length: > 0 };

    /// <summary>The JSON kind of <c>account</c> for diagnostics: <c>missing</c> when Bold left the field out, <c>Null</c> for an explicit null.</summary>
    internal string AccountKind => KindOf(Account);

    /// <summary>The JSON kind of <c>invitation</c> for diagnostics, without its contents.</summary>
    internal string InvitationKind => KindOf(Invitation);

    /// <summary>The names of the properties of the account object, for diagnostics; never their values.</summary>
    internal IReadOnlyList<string> AccountKeys => Account.ValueKind is JsonValueKind.Object
        ? [.. Account.EnumerateObject().Select(property => property.Name)] : [];

    private static string KindOf(JsonElement element) => element.ValueKind is JsonValueKind.Undefined ? "missing" : element.ValueKind.ToString();

    /// <summary>The names of the checks of <see cref="IsTemporaryUserOf"/> that this user fails; empty for a temporary user.</summary>
    internal IReadOnlyList<string> MismatchesFor(string reference, string bookingId)
    {
        var failed = new List<string>();
        AddIf(failed, ExternalId != reference, "externalId");
        AddIf(failed, Remarks != $"Reservering {bookingId}", "remarks");
        AddIf(failed, SuperUser is true, "superUser");
        AddIf(failed, !string.IsNullOrEmpty(EmailAddress), "emailAddress");
        AddIf(failed, !string.IsNullOrEmpty(PhoneNumber), "phoneNumber");
        AddIf(failed, AccountShowsAPerson, "account");
        AddIf(failed, !HasOpenInvitation, "invitation");
        return failed;
    }

    /// <summary>The names of the modelled fields that came back with a value (not null or missing), for diagnostics, apart from the ownership checks. The values are not read.</summary>
    internal IReadOnlyList<string> PresentFields()
    {
        var present = new List<string>();
        AddIf(present, ExternalId is not null, "externalId");
        AddIf(present, Remarks is not null, "remarks");
        AddIf(present, SuperUser is not null, "superUser");
        AddIf(present, EmailAddress is not null, "emailAddress");
        AddIf(present, PhoneNumber is not null, "phoneNumber");
        AddIf(present, Account.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined), "account");
        AddIf(present, Invitation.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined), "invitation");
        return present;
    }

    private static void AddIf(List<string> names, bool condition, string name)
    {
        if (condition) {
            names.Add(name);
        }
    }
}
