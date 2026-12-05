using System.Text.RegularExpressions;

namespace Scpp.Foundation.Access.Api.Configuration;

/// <summary>
/// Where requests are stored: the project's one Firestore database. In Development a local Firestore emulator can stand in.
/// </summary>
/// <param name="ProjectId">The Google Cloud project that holds the database.</param>
/// <param name="EmulatorHost">The <c>host:port</c> of a Firestore emulator; null for the real service.</param>
internal sealed partial record FirestoreSettings(string ProjectId, string? EmulatorHost)
{
    private const string ConfigurationError =
        "Configure Access:Firestore:ProjectId as a Google Cloud project id. Access:Firestore:EmulatorHost (host:port of a local " +
        "emulator) is allowed in Development only.";

    internal Uri BaseUri => new(EmulatorHost is null ? "https://firestore.googleapis.com/" : $"http://{EmulatorHost}/");

    internal static FirestoreSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var projectId = configuration["Access:Firestore:ProjectId"];
        var emulator = configuration["Access:Firestore:EmulatorHost"];
        var emulatorAllowed = string.IsNullOrEmpty(emulator) || environment.IsDevelopment() && EmulatorHostPattern().IsMatch(emulator);
        if (string.IsNullOrEmpty(projectId) || !ProjectIdPattern().IsMatch(projectId) || !emulatorAllowed) {
            throw new InvalidOperationException(ConfigurationError);
        }

        return new(projectId, string.IsNullOrEmpty(emulator) ? null : emulator);
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{4,28}[a-z0-9]$")]
    private static partial Regex ProjectIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9.-]+:\d{1,5}$")]
    private static partial Regex EmulatorHostPattern();
}
