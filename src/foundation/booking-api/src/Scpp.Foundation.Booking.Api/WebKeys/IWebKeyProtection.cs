namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IWebKeyProtection
{
    Task<string?> EncryptAsync(string reference, string url, CancellationToken cancellationToken);
    Task<string?> DecryptAsync(string reference, string ciphertext, CancellationToken cancellationToken);
}
