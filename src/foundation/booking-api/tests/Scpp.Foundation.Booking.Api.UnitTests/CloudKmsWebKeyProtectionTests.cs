using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class CloudKmsWebKeyProtectionTests
{
    private const string Url = "https://app.boldsmartlock.com/webkey/abc-secret-link";
    private const string Reference = "scpp-booking:63024133-5b7f-4199-bc0c-d049f6e750f5:5e2b18";
    private static readonly string KeyUrl = $"https://cloudkms.googleapis.com/v1/{ManagementHost.ValidKmsKey}";

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static (CloudKmsWebKeyProtection Protection, KmsStubHandler Kms, CollectingLoggerProvider Log) Start()
    {
        var kms = new KmsStubHandler();
        var log = new CollectingLoggerProvider();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Booking:WebKeys:KmsKey"] = ManagementHost.ValidKmsKey })
            .Build();
        using var loggers = LoggerFactory.Create(builder => builder.AddProvider(log));
        var protection = new CloudKmsWebKeyProtection(new KmsClientFactory(kms), config, TimeProvider.System,
            loggers.CreateLogger<CloudKmsWebKeyProtection>());
        return (protection, kms, log);
    }

    private static string[] Keys(string body) => JsonDocument.Parse(body).RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray();

    [TestMethod]
    public async Task EncryptSendsOnlyThePlaintextAndTheReference()
    {
        var (protection, kms, _) = Start();
        kms.Respond(HttpStatusCode.OK, """{"ciphertext":"c2VhbGVk"}""");

        var ciphertext = await protection.EncryptAsync(Reference, Url, CancellationToken.None);

        Assert.AreEqual("c2VhbGVk", ciphertext);
        var request = kms.Requests.Single();
        Assert.AreEqual($"{KeyUrl}:encrypt", request.Uri?.ToString());
        CollectionAssert.AreEqual(new[] { "additionalAuthenticatedData", "plaintext" }, Keys(request.Body));
        using var document = JsonDocument.Parse(request.Body);
        Assert.AreEqual(Base64(Url), document.RootElement.GetProperty("plaintext").GetString());
        Assert.AreEqual(Base64(Reference), document.RootElement.GetProperty("additionalAuthenticatedData").GetString());
    }

    [TestMethod]
    public async Task DecryptSendsOnlyTheCiphertextAndTheReference()
    {
        var (protection, kms, _) = Start();
        kms.Respond(HttpStatusCode.OK, $$"""{"plaintext":"{{Base64(Url)}}"}""");

        var url = await protection.DecryptAsync(Reference, "c2VhbGVk", CancellationToken.None);

        Assert.AreEqual(Url, url);
        var request = kms.Requests.Single();
        Assert.AreEqual($"{KeyUrl}:decrypt", request.Uri?.ToString());
        CollectionAssert.AreEqual(new[] { "additionalAuthenticatedData", "ciphertext" }, Keys(request.Body));
        using var document = JsonDocument.Parse(request.Body);
        Assert.AreEqual("c2VhbGVk", document.RootElement.GetProperty("ciphertext").GetString());
        Assert.AreEqual(Base64(Reference), document.RootElement.GetProperty("additionalAuthenticatedData").GetString());
    }

    [TestMethod]
    public async Task EncryptThenDecryptReturnsTheUrl()
    {
        var (protection, kms, _) = Start();
        kms.Respond(HttpStatusCode.OK, """{"ciphertext":"c2VhbGVk","name":"ignored"}""");
        kms.Respond(HttpStatusCode.OK, $$"""{"plaintext":"{{Base64(Url)}}"}""");

        var ciphertext = await protection.EncryptAsync(Reference, Url, CancellationToken.None);
        var url = await protection.DecryptAsync(Reference, ciphertext!, CancellationToken.None);

        Assert.AreEqual(Url, url);
        Assert.AreEqual(2, kms.Requests.Count);
    }

    [TestMethod]
    public async Task ARejectedRequestLogsTheStatusAndFieldNamesButNeitherMessageNorUrl()
    {
        var (protection, kms, log) = Start();
        kms.Respond(HttpStatusCode.BadRequest, $$$"""
            {"error":{"code":400,"message":"Invalid JSON payload received. Unknown name \"ciphertext\": {{{Base64(Url)}}} {{{Url}}}",
            "status":"INVALID_ARGUMENT","details":[{"@type":"type.googleapis.com/google.rpc.BadRequest",
            "fieldViolations":[{"field":"ciphertext","description":"Cannot find field: {{{Base64(Url)}}}"}]}]}}
            """);

        var ciphertext = await protection.EncryptAsync(Reference, Url, CancellationToken.None);

        Assert.IsNull(ciphertext);
        StringAssert.Contains(log.Text, "Cloud KMS encrypt returned status 400 (INVALID_ARGUMENT; fields ciphertext)");
        Assert.IsFalse(log.Text.Contains("Invalid JSON payload", StringComparison.Ordinal));
        Assert.IsFalse(log.Text.Contains("Cannot find field", StringComparison.Ordinal));
        Assert.IsFalse(log.Text.Contains(Url, StringComparison.Ordinal));
        Assert.IsFalse(log.Text.Contains(Base64(Url), StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task AnUnreadableErrorBodyLogsOnlyTheStatus()
    {
        var (protection, kms, log) = Start();
        kms.Respond(HttpStatusCode.InternalServerError, "<html>oops</html>");

        var ciphertext = await protection.EncryptAsync(Reference, Url, CancellationToken.None);

        Assert.IsNull(ciphertext);
        StringAssert.Contains(log.Text, "Cloud KMS encrypt returned status 500");
        Assert.IsFalse(log.Text.Contains("oops", StringComparison.Ordinal));
    }
}
