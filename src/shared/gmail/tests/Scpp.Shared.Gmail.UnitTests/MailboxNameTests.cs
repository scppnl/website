namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class MailboxNameTests
{
    [TestMethod]
    [DataRow("Blokhut De Wildert")]
    [DataRow("A")]
    [DataRow("Stichting (De Wildert) - Reserveringen, 1.0")]
    public void PlainNamesAreAccepted(string name) => Assert.IsTrue(MailboxName.IsValid(name));

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow(" Blokhut")]
    [DataRow("Blokhut ")]
    [DataRow("Blokhut \"De\" Wildert")]
    [DataRow("Blokhut\\Wildert")]
    [DataRow("Blokhut\r\nBcc: victim@example.org")]
    [DataRow("Blokhut\nWildert")]
    [DataRow("Blokhut\tWildert")]
    [DataRow("Blokhut Wildért")]
    [DataRow("Blokhut 😀")]
    public void UnsafeNamesAreRejected(string? name) => Assert.IsFalse(MailboxName.IsValid(name));

    [TestMethod]
    public void ANameOf64CharactersIsAcceptedAndOf65IsNot()
    {
        Assert.IsTrue(MailboxName.IsValid(new string('a', 64)));
        Assert.IsFalse(MailboxName.IsValid(new string('a', 65)));
    }
}
