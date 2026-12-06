using System.Security.Cryptography;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestId
{
    private const int Length = 20;

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>An unguessable 20-character id (about 119 bits), which is also a valid Firestore document id.</summary>
    internal static string New() => new(RandomNumberGenerator.GetItems<char>(Alphabet, Length));

    /// <summary>
    /// Whether the text has the shape of an id this API generates. Anything else cannot exist, so it never reaches Firestore.
    /// </summary>
    internal static bool IsValid(string? id) => id is { Length: Length } && id.All(character => Alphabet.Contains(character));
}
