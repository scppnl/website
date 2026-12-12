using System.Text.RegularExpressions;

namespace Scpp.Shared.Firestore;

/// <summary>
/// Where documents are stored: the project's one Firestore database. In Development a local Firestore emulator can stand in.
/// </summary>
/// <param name="ProjectId">The Google Cloud project that holds the database.</param>
/// <param name="EmulatorHost">The <c>host:port</c> of a Firestore emulator; null for the real service.</param>
public sealed partial record FirestoreSettings(string ProjectId, string? EmulatorHost)
{
    /// <summary>The address of the Firestore REST API, or of the emulator.</summary>
    public Uri BaseUri => new(EmulatorHost is null ? "https://firestore.googleapis.com/" : $"http://{EmulatorHost}/");

    /// <summary>The path of the documents of the <c>(default)</c> database, without a trailing slash.</summary>
    public string DocumentsPath => $"v1/projects/{ProjectId}/databases/(default)/documents";

    /// <summary>
    /// Reads <c>{section}:ProjectId</c> and, in Development only, <c>{section}:EmulatorHost</c>. Throws an
    /// <see cref="InvalidOperationException"/> that only names the settings when they are missing or malformed.
    /// </summary>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="environment">The host environment, which decides whether an emulator is allowed.</param>
    /// <param name="section">The configuration section of the API, for example <c>Booking:Firestore</c>.</param>
    public static FirestoreSettings Load(IConfiguration configuration, IHostEnvironment environment, string section)
    {
        var projectId = configuration[$"{section}:ProjectId"];
        var emulator = configuration[$"{section}:EmulatorHost"];
        var emulatorAllowed = string.IsNullOrEmpty(emulator) || environment.IsDevelopment() && EmulatorHostPattern().IsMatch(emulator);
        if (string.IsNullOrEmpty(projectId) || !ProjectIdPattern().IsMatch(projectId) || !emulatorAllowed) {
            throw new InvalidOperationException(
                $"Configure {section}:ProjectId as a Google Cloud project id. {section}:EmulatorHost (host:port of a local " +
                "emulator) is allowed in Development only.");
        }

        return new(projectId, string.IsNullOrEmpty(emulator) ? null : emulator);
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{4,28}[a-z0-9]$")]
    private static partial Regex ProjectIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9.-]+:\d{1,5}$")]
    private static partial Regex EmulatorHostPattern();
}
