# Gmail sending

The library that sends mail through the Gmail API for the booking, contact and access APIs. A mailbox
authorizes the app once (scope `gmail.send` only); the refresh token that results is kept in Secret
Manager and handed to the API as the JSON `{"client_id", "client_secret", "refresh_token"}`. It is
AOT-compatible, logs nothing itself, and has no endpoints.

Changing it changes the images of the APIs that use it, so **bump the version of each of them**
(`access-api`, `booking-api`, `contact-api`) in the same change; CI's "Check API image versions are
unused" otherwise fails.

## Using it

```csharp
// Setup: reads the JSON when first needed, and registers the sender and the token cache.
builder.Services.AddGmail(provider => provider.GetRequiredService<MyEmailSettings>().Credentials);

// Settings, at startup, in every environment:
var credentials = GmailCredentials.Load(configuration["MY_GMAIL_OAUTH_JSON"], "Configure MY_GMAIL_OAUTH_JSON …");

// Sending: build the message, send it, log in your own words.
var raw = GmailRawMessage.Create(new GmailMessage { From = …, To = …, ReplyTo = …, Subject = …, Text = … }, clock.GetUtcNow());
var result = await sender.SendAsync(raw, cancellationToken);   // GmailSender, injected
if (!result.Accepted) logger.LogWarning("… unavailable ({FailureCategory})", result.FailureCategory);
```

- **`GmailCredentials.Load`** throws an `InvalidOperationException` with only the message you give it
  when the JSON is missing, malformed or incomplete. Never log the JSON or a parser's message.
- **`GmailRawMessage.Create`** only lets single plain addresses into a header
  (`MailboxAddress.IsValid`; otherwise `ArgumentException`). The subject and the text are encoded, so
  nothing in them can add a header. The Message-ID takes the domain of `From`.
- **`GmailSender.SendAsync`** never retries. Getting the access token and sending share one deadline of
  15 seconds. Once sending has started it is finished even when the caller goes away, so a message that
  was sent is never reported as not sent; cancelling before that throws `OperationCanceledException`.
  A `401` from Gmail drops the cached token, so the next message gets a new one.
- **Failure categories** (`GmailSendResult.FailureCategory`): `oauth-rejected`, `oauth-rejected-invalid-grant`,
  `oauth-rejected-invalid-client`, `oauth-rejected-unauthorized-client`, `oauth-invalid-response`,
  `gmail-unauthorized`, `gmail-rejected`, `gmail-invalid-response`, `invalid-response`, `timeout`,
  `network`. They are fixed values, never a provider body or an exception message, so they are safe to log.
  When Google's token endpoint refuses the refresh token, only its `error` code is read, and only the codes
  `invalid_grant` (refresh token expired or revoked: repeat the mailbox consent), `invalid_client` (the OAuth client is
  gone or its secret is wrong) and `unauthorized_client` become their own category; anything else stays `oauth-rejected`.
- Gmail accepting a message is not a promise that it reaches an inbox, and there is no queue or
  deduplication: a timeout after Gmail accepted a message reports a failure for a message that was sent.

Tests replace the transports: `services.AddHttpClient(GmailClients.OAuth)` and
`services.AddHttpClient(GmailClients.Send)` with `.ConfigurePrimaryHttpMessageHandler(...)`.

## Getting credentials for a mailbox

The setup is in the [booking API's guide](../../foundation/booking-api/README.md#gmail-configuration-and-rollout)
(OAuth app, Web application client, the Gmail-send-only scope). Any sign-in that requests offline
access for exactly `https://www.googleapis.com/auth/gmail.send` yields a usable refresh token; check
that the granted `scope` is only that.

```sh
npm run nx -- run gmail:test
```
