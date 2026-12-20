using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Api.WebKeys.Bold;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BoldWebKeySettingsTests
{
    private static readonly string[] Keys =
    [
        "Booking:WebKeys:OrganizationId", "Booking:WebKeys:LargeFrontDoor", "Booking:WebKeys:SmallFrontDoor",
        "Booking:WebKeys:BothFrontDoors", "BOOKING_BOLD_API_KEY_JSON",
    ];

    private static Dictionary<string, string?> Complete() => new()
    {
        ["Booking:WebKeys:OrganizationId"] = "142540",
        ["Booking:WebKeys:LargeFrontDoor"] = "162489",
        ["Booking:WebKeys:SmallFrontDoor"] = "162680",
        ["Booking:WebKeys:BothFrontDoors"] = "18913",
        ["BOOKING_BOLD_API_KEY_JSON"] = BoldWebKeyStub.ApiKeyJson,
    };

    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [TestMethod]
    public void TheSettingsAreRead()
    {
        var settings = BoldWebKeySettings.Load(Configuration(Complete()));

        Assert.AreEqual(142540, settings.OrganizationId);
        Assert.AreEqual(162489, settings.LargeFrontDoor);
        Assert.AreEqual(162680, settings.SmallFrontDoor);
        Assert.AreEqual(18913, settings.BothFrontDoors);
    }

    [TestMethod]
    [DynamicData(nameof(MissingOrInvalid))]
    public void AMissingOrInvalidSettingIsRefusedWithoutTheKey(string key, string? value)
    {
        var values = Complete();
        values[key] = value;

        var exception = Assert.Throws<InvalidOperationException>(() => BoldWebKeySettings.Load(Configuration(values)));

        Assert.DoesNotContain(BoldWebKeyStub.Secret, exception.Message);
    }

    public static IEnumerable<object?[]> MissingOrInvalid() =>
        Keys.SelectMany(key => new[] { new object?[] { key, null }, [key, "zero"], [key, "0"], [key, "-1"] })
            .Where(row => (string)row[0]! != "BOOKING_BOLD_API_KEY_JSON" || row[1] is null or "zero");

    [TestMethod]
    public void ACredentialWithoutASecretIsRefusedWithoutItsContent()
    {
        var values = Complete();
        values["BOOKING_BOLD_API_KEY_JSON"] = """{"key_id":"leaky-key-id"}""";

        var exception = Assert.Throws<InvalidOperationException>(() => BoldWebKeySettings.Load(Configuration(values)));

        Assert.DoesNotContain("leaky-key-id", exception.Message);
    }

    [TestMethod]
    [DataRow("OrganizationId")]
    [DataRow("BothFrontDoors")]
    public void TheHostDoesNotStartWithWebKeysEnabledAndASettingMissing(string setting)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            ManagementHost.Configure(builder);
            ManagementHost.ConfigureWebKeys(builder);
            builder.Configuration[$"Booking:WebKeys:{setting}"] = null;
        }));

        StringAssert.Contains(exception.Message, "Booking:WebKeys");
        Assert.DoesNotContain(BoldWebKeyStub.Secret, exception.Message);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not a key")]
    [DataRow("projects/p/locations/l/keyRings/k")]
    [DataRow("projects/p/locations/l/keyRings/k/cryptoKeys/c/cryptoKeyVersions/1")]
    [DataRow("projects/p/locations/l/keyRings/k/cryptoKeys/c?x=1")]
    public void TheHostDoesNotStartWithWebKeysEnabledAndNoValidKmsKey(string? key)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            ManagementHost.Configure(builder);
            ManagementHost.ConfigureWebKeys(builder);
            builder.Configuration["Booking:WebKeys:KmsKey"] = key;
        }));

        StringAssert.Contains(exception.Message, "Booking:WebKeys:KmsKey");
    }

    [TestMethod]
    public async Task WithWebKeysDisabledNoKmsKeyIsNeeded()
    {
        await using var api = await ManagementApi.StartAsync();

        Assert.IsNull(api.Services.GetRequiredService<IConfiguration>()["Booking:WebKeys:KmsKey"]);
    }

    [TestMethod]
    public void TheHostDoesNotStartWithWebKeysEnabledAndNoApiKey()
    {
        Assert.Throws<InvalidOperationException>(() => BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            ManagementHost.Configure(builder);
            ManagementHost.ConfigureWebKeys(builder);
            builder.Configuration["BOOKING_BOLD_API_KEY_JSON"] = null;
        }));
    }

    [TestMethod]
    public async Task ASettingThatIsNoLongerUsedIsIgnored()
    {
        var values = Complete();
        values["Booking:WebKeys:Receiver"] = "1202155";

        Assert.AreEqual(162489, BoldWebKeySettings.Load(Configuration(values)).LargeFrontDoor);
        await using var api = await ManagementApi.StartAsync(bold: new BoldWebKeyStub());
        Assert.IsNull(api.Services.GetRequiredService<IConfiguration>()["Booking:WebKeys:Receiver"]);
    }

    [TestMethod]
    public async Task WithWebKeysDisabledNothingOfBoldIsNeeded()
    {
        await using var api = await ManagementApi.StartAsync();

        Assert.IsEmpty(api.Services.GetServices<IBookingWebKeyProvider>());
        Assert.IsNull(api.Services.GetService<BoldWebKeySettings>());
    }

    [TestMethod]
    public async Task WithWebKeysEnabledTheBoldProviderIsUsed()
    {
        await using var api = await ManagementApi.StartAsync(bold: new BoldWebKeyStub());

        Assert.IsInstanceOfType<BoldWebKeyProvider>(api.Services.GetRequiredService<IBookingWebKeyProvider>());
    }
}
