using System.Security.Cryptography;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestId
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>An unguessable 20-character id (about 119 bits), which is also a valid Firestore document id.</summary>
    internal static string New() => new(RandomNumberGenerator.GetItems<char>(Alphabet, 20));
}
