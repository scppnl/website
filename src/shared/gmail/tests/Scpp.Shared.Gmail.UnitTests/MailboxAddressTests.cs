namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class MailboxAddressTests
{
    [TestMethod]
    [DataRow("a@example.org\r\nBcc: victim@example.org")]
    [DataRow("a@example.org,b@example.org")]
    [DataRow("Name<a@example.org>")]
    [DataRow("a@example.org\n")]
    [DataRow("")]
    [DataRow(null)]
    public void UnsafeAddressesAreRejected(string? address) => Assert.IsFalse(MailboxAddress.IsValid(address));

    [TestMethod]
    [DataRow("renter@example.org")]
    [DataRow("renter@localhost")]
    public void SafeSingleMailboxesAreAccepted(string address) => Assert.IsTrue(MailboxAddress.IsValid(address));

    [TestMethod]
    public void AddressesOverTheLimitAreRejected() => Assert.IsFalse(MailboxAddress.IsValid(new string('a', 250) + "@example.org"));
}
