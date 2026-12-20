using System.Text.RegularExpressions;

namespace Scpp.Shared.Firestore;

public sealed partial record FirestoreSettings(string ProjectId, string? EmulatorHost)
{
    public Uri BaseUri => new(EmulatorHost is null ? "https://firestore.googleapis.com/" : $"http://{EmulatorHost}/");

    public string DocumentsPath => $"v1/projects/{ProjectId}/databases/(default)/documents";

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
