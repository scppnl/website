using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.UnitTests.Email;

[TestClass]
public sealed class AccessLockNamesTests
{
    [TestMethod]
    public void EveryLockHasTheNameTheFoundationSiteShows()
    {
        CollectionAssert.AreEqual(
            new[] { "Voordeur grote gebouw", "Voordeur kleine gebouw", "Magazijn binnendeur", "Magazijn buitendeur" },
            Enum.GetValues<AccessLockId>().Select(AccessLockNames.Of).ToArray());
    }

    [TestMethod]
    public void ALockWithoutANameIsAMistakeNotAnEmptyString() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AccessLockNames.Of((AccessLockId)99));

    [TestMethod]
    public void TheListKeepsTheOrderOfTheRequest() =>
        Assert.AreEqual("Magazijn buitendeur, Voordeur grote gebouw",
            AccessLockNames.List([AccessLockId.WarehouseOuterDoor, AccessLockId.FrontDoorLargeBuilding]));
}
