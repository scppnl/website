using Scpp.Foundation.Booking.Api.WebKeys.Bold;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BoldUserNameTests
{
    [TestMethod]
    [DataRow("Jan de Vries", "Jan", "de Vries")]
    [DataRow("Anne", "Anne", null)]
    [DataRow("  Anne   de   Vries  ", "Anne", "de Vries")]
    [DataRow("Anne\tde\nVries", "Anne", "de Vries")]
    [DataRow("An\u0000ne\u200B de V\u0007ries", "Anne", "de Vries")]
    [DataRow("Jan van der Berg-Smit", "Jan", "van der Berg-Smit")]
    [DataRow("", "Huurder", null)]
    [DataRow("   ", "Huurder", null)]
    [DataRow(null, "Huurder", null)]
    [DataRow("\u0000\u0007", "Huurder", null)]
    public void ANameIsSplitAtTheFirstSpace(string? name, string first, string? last)
    {
        var result = BoldUserName.From(name);

        Assert.AreEqual(first, result.FirstName);
        Assert.AreEqual(last, result.LastName);
    }

    [TestMethod]
    public void EachPartIsCutToASafeLength()
    {
        var result = BoldUserName.From($"{new string('a', 250)} {new string('b', 250)}");

        Assert.AreEqual(BoldUserName.MaxLength, result.FirstName.Length);
        Assert.AreEqual(BoldUserName.MaxLength, result.LastName!.Length);
    }

    [TestMethod]
    public void ACutNeverEndsInHalfOfASurrogatePair()
    {
        var name = new string('a', BoldUserName.MaxLength - 1) + "\U0001F600" + "x";

        var result = BoldUserName.From(name);

        Assert.AreEqual(BoldUserName.MaxLength - 1, result.FirstName.Length);
        Assert.IsFalse(char.IsHighSurrogate(result.FirstName[^1]));
    }
}
