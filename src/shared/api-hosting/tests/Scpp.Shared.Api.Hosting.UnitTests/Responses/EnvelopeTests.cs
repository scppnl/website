using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Scpp.Shared.Api.Hosting.UnitTests.Testing;

namespace Scpp.Shared.Api.Hosting.UnitTests.Responses;

[TestClass]
public sealed class EnvelopeTests
{
    [TestMethod]
    public async Task DataIsWrappedWithAnEmptyErrorAndTheTrace()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/widget");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("application/json; charset=utf-8", response.Content.Headers.ContentType!.ToString());
        Assert.AreEqual("sprocket", body.RootElement.GetProperty("data").GetProperty("name").GetString());
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("error").ValueKind);
        Assert.AreEqual(32, body.RootElement.GetProperty("trace").GetProperty("traceId").GetString()!.Length);
        CollectionAssert.AreEquivalent(new[] { "data", "error", "trace" }, body.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
    }

    [TestMethod]
    public async Task CollectionsAreWrappedToo()
    {
        await using var host = await TestHost.StartAsync();

        using var body = JsonDocument.Parse(await host.Client.GetStringAsync("/widgets"));

        Assert.AreEqual(2, body.RootElement.GetProperty("data").GetArrayLength());
    }

    [TestMethod]
    public async Task CreatedHasALocationAndTheData()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.PostAsJsonAsync("/widget", new Widget("cog"), TestJsonContext.Default.Widget);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual("/widget/cog", response.Headers.Location!.ToString());
        Assert.AreEqual("cog", body.RootElement.GetProperty("data").GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task EmptyIs200WithNullDataAndNullError()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/empty");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("data").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("error").ValueKind);
        Assert.IsTrue(body.RootElement.TryGetProperty("trace", out _));
    }

    [TestMethod]
    public async Task ValidationErrorsListTheFields()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/invalid");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("data").ValueKind);
        Assert.AreEqual(400, error.GetProperty("status").GetInt32());
        Assert.AreEqual("validation-failed", error.GetProperty("code").GetString());
        Assert.AreEqual("Enter a name.", error.GetProperty("fields").GetProperty("name")[0].GetString());
    }

    [TestMethod]
    public async Task AnErrorWithItsOwnCodeCanNameTheFieldsToBlame()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync("/taken");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("slot-unavailable", error.GetProperty("code").GetString());
        Assert.AreEqual("ochtend", error.GetProperty("fields").GetProperty("dayparts")[0].GetString());
    }

    [TestMethod]
    [DataRow("/missing", 404, "not-found")]
    [DataRow("/conflict", 409, "conflict")]
    [DataRow("/unavailable", 503, "unavailable")]
    public async Task OtherErrorsHaveAStatusACodeAndAMessageButNoFields(string path, int status, string code)
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.Client.GetAsync(path);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");

        Assert.AreEqual(status, (int)response.StatusCode);
        Assert.AreEqual(status, error.GetProperty("status").GetInt32());
        Assert.AreEqual(code, error.GetProperty("code").GetString());
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.IsFalse(error.TryGetProperty("fields", out _));
    }
}
