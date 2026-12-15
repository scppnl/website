using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The request bodies are the final contract: malformed ones are refused before the logic is reached.</summary>
[TestClass]
public sealed class ContractTests
{
    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("""{"category":"kamp","locks":["voordeur-onbekend"],"start":"2026-12-12T10:00:00Z","end":"2026-12-12T12:00:00Z","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":"voordeur-grote-gebouw","start":"2026-12-12T10:00:00Z","end":"2026-12-12T12:00:00Z","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":[],"start":"2026-12-12T10:00:00Z","end":"2026-12-12T12:00:00Z"}""")]
    [DataRow("""{"category":"kamp","locks":[0],"start":"2026-12-12T10:00:00Z","end":"2026-12-12T12:00:00Z","reason":"Opruimen na de kerstmarkt"}""")]
    // Local times without an offset were the old contract; they would be read in the server's zone, so they are refused.
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":"2026-12-12T10:00","end":"2026-12-12T12:00","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":"2026-12-12T10:00:00","end":"2026-12-12T12:00:00","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":"2026-12-12","end":"2026-12-13","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":1797069600,"end":1797076800,"reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":"later","end":"2026-12-12T12:00:00Z","reason":"Opruimen na de kerstmarkt"}""")]
    [DataRow("""{"category":"kamp","locks":["voordeur-grote-gebouw"],"start":null,"end":"2026-12-12T12:00:00Z","reason":"Opruimen na de kerstmarkt"}""")]
    public async Task MalformedSubmissionIsABadRequest(string body)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Valid(), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("""{"outcome":"pending"}""")]
    [DataRow("""{"outcome":"Approved"}""")]
    [DataRow("""{"outcome":7}""")]
    [DataRow("""{"outcome":0}""")]
    [DataRow("""{"outcome":"0"}""")]
    public async Task MalformedDecisionIsABadRequest(string body)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, "/access/requests/" + AccessRequests.Id + "/decision", TestTokens.Manager(), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [DataRow("""{"outcome":"approved"}""")]
    [DataRow("""{"outcome":"rejected","comment":"Te vroeg","notify":false}""")]
    public async Task DecisionWithOnlyTheOutcomeOrAllFieldsIsAccepted(string body)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending());

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, "/access/requests/" + AccessRequests.Id + "/decision", TestTokens.Manager(), body);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    [DataRow("status=pending", HttpStatusCode.OK)]
    [DataRow("status=approved", HttpStatusCode.OK)]
    [DataRow("status=nonsense", HttpStatusCode.BadRequest)]
    [DataRow("status=Pending", HttpStatusCode.BadRequest)]
    [DataRow("status=", HttpStatusCode.BadRequest)]
    [DataRow("", HttpStatusCode.OK)]
    public async Task ListAcceptsAStatusFilter(string query, HttpStatusCode expected)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access/requests?" + query, TestTokens.Manager());

        Assert.AreEqual(expected, response.StatusCode);
    }
}
