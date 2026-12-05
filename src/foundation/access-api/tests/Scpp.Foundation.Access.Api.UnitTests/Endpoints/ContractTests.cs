using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The request bodies are the final contract already: malformed ones are refused before the logic is reached.</summary>
[TestClass]
public sealed class ContractTests
{
    [TestMethod]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("""{"locks":["voordeur-onbekend"],"start":"2026-12-12T10:00","end":"2026-12-12T12:00","reason":"x"}""")]
    [DataRow("""{"locks":"voordeur-grote-gebouw","start":"2026-12-12T10:00","end":"2026-12-12T12:00","reason":"x"}""")]
    [DataRow("""{"locks":[],"start":"2026-12-12T10:00","end":"2026-12-12T12:00"}""")]
    [DataRow("""{"locks":[0],"start":"2026-12-12T10:00","end":"2026-12-12T12:00","reason":"x"}""")]
    public async Task MalformedSubmissionIsABadRequest(string body)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access-requests", TestTokens.Valid(), body);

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

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, "/access-requests/abc123/decision", TestTokens.Manager(), body);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [DataRow("""{"outcome":"approved"}""")]
    [DataRow("""{"outcome":"rejected","comment":"Te vroeg","notify":false}""")]
    public async Task DecisionWithOnlyTheOutcomeOrAllFieldsIsAccepted(string body)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Put, "/access-requests/abc123/decision", TestTokens.Manager(), body);

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
    }

    [TestMethod]
    [DataRow("status=pending")]
    [DataRow("status=nonsense")]
    [DataRow("")]
    public async Task ListAcceptsAStatusFilter(string query)
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await host.SendWithTokenAsync(HttpMethod.Get, "/access-requests?" + query, TestTokens.Manager());

        Assert.AreEqual(HttpStatusCode.NotImplemented, response.StatusCode);
    }
}
