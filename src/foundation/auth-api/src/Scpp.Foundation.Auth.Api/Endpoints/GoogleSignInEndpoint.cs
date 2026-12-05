using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Serialization;
using Scpp.Foundation.Auth.Api.Sessions;

namespace Scpp.Foundation.Auth.Api.Endpoints;

/// <summary>Starts the authorization code flow with PKCE, state and nonce.</summary>
internal sealed class GoogleSignInEndpoint(AuthSettings settings, CookieProtector protector, TimeProvider clock)
{
    internal const string SelectAccount = "select_account";
    internal static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);

    internal IResult Get(HttpContext context)
    {
        // Only the one known prompt value and a plain local return page are ever honoured; nothing else from the
        // query is forwarded, and the return page is never sent to Google.
        var selectAccount = context.Request.Query["prompt"].ToString() == SelectAccount;
        var returnPath = AuthSettings.AllowedReturnPath(context.Request.Query["return"].ToString());
        if (!string.Equals(context.Request.Host.Value, settings.ApiOrigin.Authority, StringComparison.OrdinalIgnoreCase)) {
            return RedirectToCanonicalHost(selectAccount, returnPath);
        }

        var pkce = PkcePair.Create();
        var flow = new FlowPayload
        {
            State = PkcePair.Random(),
            Nonce = PkcePair.Random(),
            CodeVerifier = pkce.Verifier,
            CreatedAt = clock.GetUtcNow().ToUnixTimeSeconds(),
            ReturnPath = returnPath,
        };
        var parameters = new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = settings.ClientId,
            ["redirect_uri"] = settings.CallbackUri.AbsoluteUri,
            ["scope"] = "openid email profile",
            ["state"] = flow.State,
            ["nonce"] = flow.Nonce,
            ["code_challenge"] = pkce.Challenge,
            ["code_challenge_method"] = "S256",
            ["hd"] = "*",
        };
        if (selectAccount) {
            parameters["prompt"] = SelectAccount;
        }

        context.Response.Cookies.Append(AuthCookies.Flow,
            protector.Protect(AuthCookies.Flow, JsonSerializer.SerializeToUtf8Bytes(flow, AuthJsonContext.Default.FlowPayload)),
            AuthCookies.Options(clock.GetUtcNow().Add(FlowLifetime)));
        return TypedResults.Redirect(QueryHelpers.AddQueryString(GoogleEndpoints.Authorization, parameters));
    }

    /// <summary>The flow cookie is host-only, so the flow must start on the host that receives the callback.</summary>
    private RedirectHttpResult RedirectToCanonicalHost(bool selectAccount, string? returnPath)
    {
        var carried = new Dictionary<string, string?>();
        if (selectAccount) {
            carried["prompt"] = SelectAccount;
        }

        if (returnPath is not null) {
            carried["return"] = returnPath;
        }

        var canonical = new Uri(settings.ApiOrigin, "/auth/google").AbsoluteUri;
        return TypedResults.Redirect(QueryHelpers.AddQueryString(canonical, carried));
    }
}
