namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>
/// Why Google's token endpoint refused a code exchange, from the OAuth <c>error</c> code it answered with. Only these
/// values are logged: never Google's own text, the code or the secret.
/// </summary>
internal enum TokenRejection
{
    /// <summary>The client ID and secret do not match: usually a wrong or badly uploaded client secret.</summary>
    InvalidClient,

    /// <summary>The code is invalid, expired or already used, or the PKCE verifier does not match.</summary>
    InvalidGrant,

    /// <summary>The <c>redirect_uri</c> is not registered for the client, or differs from the authorization request.</summary>
    RedirectUriMismatch,

    /// <summary>The client may not use this grant type.</summary>
    UnauthorizedClient,

    /// <summary>The request is missing or repeats a parameter.</summary>
    InvalidRequest,

    /// <summary>Any other error code, or a body without one.</summary>
    Other,
}
