using Microsoft.Extensions.Configuration;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Configuration;

[TestClass]
public sealed class BoldSettingsTests
{
    private static IConfiguration Configure(params (string Key, string? Value)[] changes)
    {
        var values = new Dictionary<string, string?>
        {
            ["Bold:OrganizationId"] = "142540",
            ["Bold:Devices:FrontDoorLargeBuilding"] = "162489",
            ["Bold:Devices:FrontDoorSmallBuilding"] = "162680",
            ["Bold:Devices:WarehouseInnerDoor"] = "128439",
            ["Bold:Devices:WarehouseOuterDoor"] = "162672",
            ["ACCESS_BOLD_API_KEY_JSON"] = BoldStub.ApiKeyJson,
        };
        foreach (var (key, value) in changes) {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [TestMethod]
    public void ValidConfigurationIsLoaded()
    {
        var settings = BoldSettings.Load(Configure());

        Assert.AreEqual(142540, settings.OrganizationId);
        Assert.AreEqual(162489, settings.Devices[AccessLockId.FrontDoorLargeBuilding]);
        Assert.AreEqual(162680, settings.Devices[AccessLockId.FrontDoorSmallBuilding]);
        Assert.AreEqual(128439, settings.Devices[AccessLockId.WarehouseInnerDoor]);
        Assert.AreEqual(162672, settings.Devices[AccessLockId.WarehouseOuterDoor]);
        Assert.AreEqual(BoldStub.KeyId, settings.Credentials.KeyId);
    }

    [TestMethod]
    public void EveryLockHasADeviceInTheTestHostToo()
    {
        Assert.HasCount(Enum.GetValues<AccessLockId>().Length, BoldStub.Devices);
    }

    [TestMethod]
    [DataRow("Bold:OrganizationId", null)]
    [DataRow("Bold:OrganizationId", "")]
    [DataRow("Bold:OrganizationId", "0")]
    [DataRow("Bold:OrganizationId", "-1")]
    [DataRow("Bold:OrganizationId", "14.2540")]
    [DataRow("Bold:OrganizationId", "organization")]
    [DataRow("Bold:Devices:FrontDoorLargeBuilding", null)]
    [DataRow("Bold:Devices:FrontDoorSmallBuilding", "0")]
    [DataRow("Bold:Devices:WarehouseInnerDoor", "inner")]
    [DataRow("Bold:Devices:WarehouseOuterDoor", "-5")]
    [DataRow("ACCESS_BOLD_API_KEY_JSON", null)]
    [DataRow("ACCESS_BOLD_API_KEY_JSON", "")]
    [DataRow("ACCESS_BOLD_API_KEY_JSON", "{secret-data")]
    [DataRow("ACCESS_BOLD_API_KEY_JSON", """{"key_id":"secret-data"}""")]
    [DataRow("ACCESS_BOLD_API_KEY_JSON", """{"key_id":"secret-data","secret":" "}""")]
    public void InvalidConfigurationStopsTheHostWithoutLeakingTheKey(string key, string? value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => BoldSettings.Load(Configure((key, value))));

        Assert.IsFalse(exception.ToString().Contains("secret-data", StringComparison.Ordinal));
        StringAssert.Contains(exception.Message, "ACCESS_BOLD_API_KEY_JSON");
    }

    [TestMethod]
    public void TheKeyIsSentAsBasicAuthenticationOfTheKeyIdAndTheSecret()
    {
        var credentials = BoldCredentials.Load(BoldStub.ApiKeyJson, "error");

        var header = credentials.Authorization();

        Assert.AreEqual("Basic", header.Scheme);
        Assert.AreEqual($"{BoldStub.KeyId}:{BoldStub.Secret}", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter!)));
    }
}
