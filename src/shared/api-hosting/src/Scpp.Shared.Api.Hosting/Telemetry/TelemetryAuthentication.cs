namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Signs every export with a token from the given metadata server, whatever the endpoint is. Only tests use it, to check the signing
/// against a collector on this machine; in production the token goes to Google's endpoint alone (see
/// <see cref="TelemetrySettings.AuthenticateWithGoogle"/>).
/// </summary>
/// <param name="MetadataHandler">The transport of the metadata server the token is fetched from.</param>
internal sealed record TelemetryAuthentication(HttpMessageHandler MetadataHandler);
