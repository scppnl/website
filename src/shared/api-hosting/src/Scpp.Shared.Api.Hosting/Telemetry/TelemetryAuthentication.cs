namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Only tests use it, to check the signing against a collector on this machine; in production the token goes to Google's
/// endpoint alone (see <see cref="TelemetrySettings.AuthenticateWithGoogle"/>).
/// </summary>
internal sealed record TelemetryAuthentication(HttpMessageHandler MetadataHandler);
