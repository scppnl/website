using System.Text.Json;
using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>
/// The three fields of an access request that the booking API reads are a contract with the access API, documented in its README: the
/// access API's tests pin the same shape from the other side. These tests fail when it changes, so a change is made on purpose.
/// </summary>
[TestClass]
public sealed class AccessPeriodDocumentTests
{
    private static FirestoreDocument Document(string fields) =>
        new("kd8wj2m5q1x0abcdefgh", "2026-12-12T12:00:00.000001Z", JsonDocument.Parse(fields).RootElement.Clone());

    [TestMethod]
    public void AnAccessRequestIsReadFromItsStatusAndPeriodAndTheIdOfTheDocument()
    {
        var document = Document("""
            {"status":{"stringValue":"approved"},
             "start":{"timestampValue":"2099-06-04T07:00:00Z"},
             "end":{"timestampValue":"2099-06-04T09:30:00.5Z"}}
            """);

        var period = AccessPeriodDocumentReader.Read(document, AccessConflictStatus.Approved);

        Assert.AreEqual(new AccessPeriod("kd8wj2m5q1x0abcdefgh", AccessConflictStatus.Approved,
            DateTimeOffset.Parse("2099-06-04T07:00:00Z"), DateTimeOffset.Parse("2099-06-04T09:30:00.5Z")), period);
    }

    [TestMethod]
    public void TheQueryAsksForExactlyTheseFieldsOfTheAccessRequestsCollection()
    {
        Assert.AreEqual("access-requests", AccessRequestFields.Collection);
        CollectionAssert.AreEqual(new[] { "status", "start", "end" }, AccessRequestFields.Mask.ToArray());
    }

    [TestMethod]
    [DataRow("""{"status":{"stringValue":"pending"},"start":{"timestampValue":"2099-06-04T07:00:00Z"},"end":{"timestampValue":"2099-06-04T09:00:00Z"}}""", DisplayName = "another status than asked for")]
    [DataRow("""{"status":{"stringValue":"approved"},"end":{"timestampValue":"2099-06-04T09:00:00Z"}}""", DisplayName = "no start")]
    [DataRow("""{"status":{"stringValue":"approved"},"start":{"timestampValue":"2099-06-04T07:00:00Z"}}""", DisplayName = "no end")]
    [DataRow("""{"start":{"timestampValue":"2099-06-04T07:00:00Z"},"end":{"timestampValue":"2099-06-04T09:00:00Z"}}""", DisplayName = "no status")]
    [DataRow("""{"status":{"stringValue":"approved"},"start":{"stringValue":"2099-06-04T07:00:00Z"},"end":{"timestampValue":"2099-06-04T09:00:00Z"}}""", DisplayName = "a start that is not a timestamp")]
    [DataRow("""{"status":{"stringValue":"approved"},"start":{"timestampValue":"2099-06-04T09:00:00Z"},"end":{"timestampValue":"2099-06-04T07:00:00Z"}}""", DisplayName = "a period that ends before it starts")]
    public void AnAccessRequestOfAnotherShapeIsAnUnusableAnswer(string fields)
    {
        var exception = Assert.ThrowsExactly<FirestoreException>(() => AccessPeriodDocumentReader.Read(Document(fields), AccessConflictStatus.Approved));

        Assert.AreEqual("invalid-response", exception.Category);
    }
}
