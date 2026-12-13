using Scpp.Foundation.Booking.Api.Management;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingIdsTests
{
    [TestMethod]
    public void ALowercaseUuidIsAnId()
    {
        Assert.IsTrue(BookingIds.IsValid("3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("3F2B8C1E-5A4D-4E6F-9B7A-0C1D2E3F4A5B")]
    [DataRow("3f2b8c1e5a4d4e6f9b7a0c1d2e3f4a5b")]
    [DataRow("3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b\n")]
    [DataRow("3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b ")]
    [DataRow("\n3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b")]
    public void AnythingElseIsNotAnId(string? id)
    {
        Assert.IsFalse(BookingIds.IsValid(id));
    }
}
