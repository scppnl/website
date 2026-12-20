namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

internal sealed record SignInAttempt(Uri Location, string State, string Nonce, string Challenge, string FlowCookie);
