# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.3] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.2] - 2026-12-13

### Added

- `GmailMessage.FromName`: the name mail programs show for the sender, so a mail from `noreply@example.org` can show as
  `Blokhut De Wildert` instead of `noreply`. `GmailRawMessage` writes `From: "Name" <address>`; without a name the header
  is the bare address, as before.
- `MailboxName` validates that name: 1 to 64 printable ASCII characters, no quotes or backslashes, no leading or trailing
  space. A message with any other name is refused with an `ArgumentException`, so a name cannot add or end a header.

## [1.0.1] - 2026-12-13

### Added

- When Google refuses the refresh token, the failure category names Google's error code if it is a known one:
  `oauth-rejected-invalid-grant` (the refresh token is expired or revoked), `oauth-rejected-invalid-client` (the OAuth client
  is gone or its secret is wrong) and `oauth-rejected-unauthorized-client`. Any other code, or an unreadable answer, stays
  `oauth-rejected`. Only the `error` code is read, never `error_description`, so nothing from the provider is logged.

## [1.0.0] - 2026-12-13

First stable version. The version number is the only change: nothing in the code or the contract differs from 0.0.2.

## [0.0.2] - 2026-12-06

### Added

- `GmailSendResult.SafeToRetry` indicates that a send failed before reaching Gmail or that Gmail
  explicitly rejected it. Callers can preserve their delivery claims when the result is uncertain.

## [0.0.1] - 2026-12-06

### Added

- The Gmail sending code that the booking and contact APIs each carried a copy of, in one library:
  `GmailCredentials` (read from the secret's JSON without ever echoing it), `GmailTokenProvider`
  (one cached access token per process, renewed a minute before it expires), `GmailSender`
  (one message, one 15-second deadline, no retry, no logging; it returns a `GmailSendResult` with a
  failure category that is safe to log), `GmailRawMessage` and `MailboxAddress`.
- `AddGmail` registers all of it, with the HTTP clients `gmail-oauth` and `gmail-send`
  (`GmailClients`) so tests can replace Google.
- `GmailRawMessage.Create` takes the Message-ID domain from the sender address, and continues a subject
  that does not fit one encoded word on folded lines instead of writing one over-long header. Every
  line of the header, the first with its `Subject: ` prefix included, stays within RFC 2047's 76
  characters: the first word holds at most 39 bytes of subject, each further word at most 45.
