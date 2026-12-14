using System.Text;
using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Reversible storage for tests. Production protection uses Cloud KMS.</summary>
internal sealed class WebKeyProtectionStub : IWebKeyProtection
{
    public Task<string?> EncryptAsync(string reference, string url, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(Convert.ToBase64String(Encoding.UTF8.GetBytes(url)));

    public Task<string?> DecryptAsync(string reference, string ciphertext, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(Encoding.UTF8.GetString(Convert.FromBase64String(ciphertext)));
}
