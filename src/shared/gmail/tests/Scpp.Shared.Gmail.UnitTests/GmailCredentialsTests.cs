namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class GmailCredentialsTests
{
    private const string Error = "Configure the credentials.";

    [TestMethod]
    public void ReadsTheThreeValues()
    {
        var credentials = GmailCredentials.Load("""{"client_id":"id","client_secret":"secret","refresh_token":"refresh"}""", Error);
        Assert.AreEqual("id", credentials.ClientId);
        Assert.AreEqual("secret", credentials.ClientSecret);
        Assert.AreEqual("refresh", credentials.RefreshToken);
    }

    [TestMethod]
    [DataRow("{secret-data")]
    [DataRow("null")]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("""{"client_id":"secret-data"}""")]
    [DataRow("""{"client_id":"secret-data","client_secret":" ","refresh_token":"secret-data"}""")]
    public void BadCredentialsFailWithOnlyTheGivenMessage(string? json)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => GmailCredentials.Load(json, Error));
        Assert.AreEqual(Error, exception.Message);
        Assert.IsFalse(exception.ToString().Contains("secret-data", StringComparison.Ordinal));
    }
}
