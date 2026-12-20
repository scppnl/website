using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Access.Api.Configuration;

/// <summary>A class, not a record, so that a stray log of it cannot print the credentials.</summary>
internal sealed class AccessEmailSettings(string from, string replyTo, string boardTo, Uri manageUrl, GmailCredentials credentials)
{
    private const string ConfigurationError =
        "Configure AccessEmail:From, AccessEmail:ReplyTo and AccessEmail:BoardTo as mailbox addresses, AccessEmail:ManageUrl as an HTTPS URL " +
        "(loopback over HTTP is allowed in Development only) and ACCESS_GMAIL_OAUTH_JSON (client_id, client_secret, refresh_token).";

    /// <summary>So a mail from the noreply address does not show as "noreply".</summary>
    internal const string FromName = "Blokhut De Wildert";

    internal string From { get; } = from;

    internal string ReplyTo { get; } = replyTo;

    internal string BoardTo { get; } = boardTo;

    internal Uri ManageUrl { get; } = manageUrl;

    internal Uri RequestUrl(string id) =>
        new UriBuilder(ManageUrl) { Path = $"{ManageUrl.AbsolutePath.TrimEnd('/')}/{Uri.EscapeDataString(id)}", Query = string.Empty }.Uri;

    internal GmailCredentials Credentials { get; } = credentials;

    internal static AccessEmailSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = GmailCredentials.Load(configuration["ACCESS_GMAIL_OAUTH_JSON"], ConfigurationError);
        var from = configuration["AccessEmail:From"];
        var replyTo = configuration["AccessEmail:ReplyTo"];
        var boardTo = configuration["AccessEmail:BoardTo"];
        var manageUrl = ParseUrl(configuration["AccessEmail:ManageUrl"], environment);
        return !MailboxAddress.IsValid(from) || !MailboxAddress.IsValid(replyTo) || !MailboxAddress.IsValid(boardTo) || manageUrl is null
            ? throw new InvalidOperationException(ConfigurationError)
            : new(from!, replyTo!, boardTo!, manageUrl, credentials);
    }

    private static Uri? ParseUrl(string? value, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value, UriKind.Absolute, out var url) ||
            url.UserInfo.Length > 0 || url.Fragment.Length > 0 || value.Any(char.IsWhiteSpace)) {
            return null;
        }

        var allowed = url.Scheme == Uri.UriSchemeHttps && !url.IsLoopback ||
            environment.IsDevelopment() && url.IsLoopback && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
        return allowed ? url : null;
    }
}
