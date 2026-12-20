namespace Scpp.Foundation.Auth.Api.Sessions;

internal sealed class FlowPayload
{
    public required string State { get; init; }
    public required string Nonce { get; init; }
    public required string CodeVerifier { get; init; }
    public required long CreatedAt { get; init; }

    public string? ReturnPath { get; init; }
}
