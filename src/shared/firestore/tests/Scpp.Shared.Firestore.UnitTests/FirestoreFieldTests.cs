using System.Text.Json;

namespace Scpp.Shared.Firestore.UnitTests;

[TestClass]
public sealed class FirestoreFieldTests
{
    [TestMethod]
    public async Task EveryKindOfFieldIsWrittenInFirestoresFormAndReadBack()
    {
        var content = FirestoreContent.Fields(fields => {
            fields.Text("text", "a");
            fields.Flag("flag", true);
            fields.Integer("integer", 30);
            fields.Instant("instant", new DateTimeOffset(2027, 3, 13, 9, 0, 0, TimeSpan.FromHours(1)));
            fields.Map("map", inner => inner.Text("inner", "b"));
            fields.TextArray("texts", ["x", "y"]);
            fields.TextArray("none", []);
            fields.MapArray("maps", [1, 2], (inner, number) => inner.Integer("n", number));
        });

        var json = await content.ReadAsStringAsync();

        Assert.AreEqual(
            ("{'fields':{'text':{'stringValue':'a'},'flag':{'booleanValue':true},'integer':{'integerValue':'30'},"
            + "'instant':{'timestampValue':'2027-03-13T08:00:00Z'},'map':{'mapValue':{'fields':{'inner':{'stringValue':'b'}}}},"
            + "'texts':{'arrayValue':{'values':[{'stringValue':'x'},{'stringValue':'y'}]}},'none':{'arrayValue':{'values':[]}},"
            + "'maps':{'arrayValue':{'values':[{'mapValue':{'fields':{'n':{'integerValue':'1'}}}},{'mapValue':{'fields':{'n':{'integerValue':'2'}}}}]}}}}").Replace('\'', '"'),
            json);

        using var document = JsonDocument.Parse(json);
        var read = document.RootElement.GetProperty("fields");
        Assert.AreEqual("a", FirestoreFieldReader.Text(read, "text"));
        Assert.IsTrue(FirestoreFieldReader.Flag(read, "flag"));
        Assert.AreEqual(30, FirestoreFieldReader.Integer(read, "integer"));
        Assert.AreEqual(new DateTimeOffset(2027, 3, 13, 8, 0, 0, TimeSpan.Zero), FirestoreFieldReader.Instant(read, "instant"));
        Assert.AreEqual("b", FirestoreFieldReader.Text(FirestoreFieldReader.Map(read, "map"), "inner"));
        CollectionAssert.AreEqual(new[] { "x", "y" }, FirestoreFieldReader.TextArray(read, "texts").ToArray());
        Assert.IsEmpty(FirestoreFieldReader.TextArray(read, "none"));
        Assert.HasCount(2, FirestoreFieldReader.MapArray(read, "maps"));
    }

    [TestMethod]
    public void AnEmptyArrayWithoutValuesReadsAsEmpty()
    {
        using var document = JsonDocument.Parse("""{"texts":{"arrayValue":{}}}""");

        Assert.IsEmpty(FirestoreFieldReader.TextArray(document.RootElement, "texts"));
    }

    [TestMethod]
    public void ADocumentThatDoesNotHaveTheExpectedShapeIsReportedAsUnusable()
    {
        using var json = JsonDocument.Parse("""{"text":{"integerValue":"1"}}""");
        var document = new FirestoreDocument("abc", "2026-12-12T12:00:00Z", json.RootElement);

        var exception = Assert.ThrowsExactly<FirestoreException>(() => document.Read(d => FirestoreFieldReader.Text(d.Fields, "text")));

        Assert.AreEqual("invalid-response", exception.Category);
    }

    [TestMethod]
    public void EnumsHaveTheirJsonNameAndOnlyThat()
    {
        Assert.AreEqual("red", EnumWireName.Of(Colour.Red, ColourContext.Default.Colour));
        Assert.IsTrue(EnumWireName.TryParse("red", ColourContext.Default.Colour, out var colour));
        Assert.AreEqual(Colour.Red, colour);
        Assert.IsFalse(EnumWireName.TryParse("Red", ColourContext.Default.Colour, out _));
        Assert.IsFalse(EnumWireName.TryParse(null, ColourContext.Default.Colour, out _));
    }
}
