using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Scpp.Shared.Firestore.UnitTests;

[TestClass]
public sealed class FirestoreSettingsTests
{
    private static IConfiguration Configuration(string? projectId, string? emulator = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Booking:Firestore:ProjectId"] = projectId,
            ["Booking:Firestore:EmulatorHost"] = emulator,
        }).Build();

    [TestMethod]
    public void AProjectIdIsEnoughForTheRealService()
    {
        var settings = FirestoreSettings.Load(Configuration("websites-514515"), new TestEnvironment("Production"), "Booking:Firestore");

        Assert.AreEqual("websites-514515", settings.ProjectId);
        Assert.IsNull(settings.EmulatorHost);
        Assert.AreEqual("https://firestore.googleapis.com/", settings.BaseUri.AbsoluteUri);
        Assert.AreEqual("v1/projects/websites-514515/databases/(default)/documents", settings.DocumentsPath);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Websites")]
    [DataRow("a")]
    [DataRow("project id")]
    public void AMissingOrMalformedProjectIdStopsStartupAndNamesTheSetting(string? projectId)
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            FirestoreSettings.Load(Configuration(projectId), new TestEnvironment("Production"), "Booking:Firestore"));

        StringAssert.Contains(exception.Message, "Booking:Firestore:ProjectId");
    }

    [TestMethod]
    public void AnEmulatorIsAllowedInDevelopmentOnly()
    {
        var settings = FirestoreSettings.Load(Configuration("scpp-test", "localhost:8080"), new TestEnvironment("Development"), "Booking:Firestore");
        Assert.AreEqual("http://localhost:8080/", settings.BaseUri.AbsoluteUri);

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            FirestoreSettings.Load(Configuration("scpp-test", "localhost:8080"), new TestEnvironment("Production"), "Booking:Firestore"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            FirestoreSettings.Load(Configuration("scpp-test", "evil.example/path"), new TestEnvironment("Development"), "Booking:Firestore"));
    }

    [TestMethod]
    public async Task AMissingProjectIdStopsTheHostFromStarting()
    {
        var builder = Host.CreateApplicationBuilder(["--environment", "Production"]);
        builder.Services.AddFirestore("Booking:Firestore");
        using var host = builder.Build();

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.StartAsync());

        StringAssert.Contains(exception.Message, "Booking:Firestore:ProjectId");
    }

    [TestMethod]
    public async Task AProjectIdLetsTheHostStartAndTheClientBeResolved()
    {
        var builder = Host.CreateApplicationBuilder(["--environment", "Production"]);
        builder.Configuration["Booking:Firestore:ProjectId"] = "websites-514515";
        builder.Services.AddFirestore("Booking:Firestore");
        using var host = builder.Build();

        await host.StartAsync();

        Assert.IsNotNull(host.Services.GetRequiredService<FirestoreClient>());
        await host.StopAsync();
    }
}
