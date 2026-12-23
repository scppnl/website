# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.11] - 2026-12-23

### Changed

- Rebuilt because the root solution gained the shared Google groups library. This API does not use it and is unchanged.

## [1.0.10] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.9] - 2026-12-13

### Changed

- Rebuilt on Scpp.Shared.Gmail 1.0.2. Contact mails are unchanged: they still show the bare sender address.

## [1.0.8] - 2026-12-13

Needs `ContactEmail__FoundationFrom` and `ContactEmail__AssociationFrom` (Terraform sets them): apply Terraform before this
image is deployed, or the API does not start. `noreply@blokhutdewildert.nl` must be a verified "Send mail as" alias of the
mailbox the credential belongs to (`noreply@scpp.nl`).

### Changed

- The sender depends on the site: foundation mails are sent from `noreply@blokhutdewildert.nl`, association mails from
  `noreply@scpp.nl`. `ContactEmail__From` is replaced by `ContactEmail__FoundationFrom` and `ContactEmail__AssociationFrom`
  and is no longer read.
- Rebuilt on Scpp.Shared.Gmail 1.0.1, which names Google's error code in the failure category when it refuses the OAuth
  credentials.

## [1.0.7] - 2026-12-13

### Changed

- Rebuilt on Scpp.Shared.Api.Hosting 1.0.0 and Scpp.Shared.Gmail 1.0.0, which only have a new version number. The API is unchanged.

## [1.0.6] - 2026-12-12

### Changed

- Rebuilt on Scpp.Shared.Firestore 0.1.0, which adds a multi-write commit and more queries the API does not use. The API is unchanged.

## [1.0.5] - 2026-12-12

### Changed

- Rebuilt on api-hosting 0.0.3, which adds an `ApiResults.Error` overload with `fields`. The API is unchanged.

## [1.0.4] - 2026-12-06

### Fixed

- Publish the contact API under a new image tag because CI already published `1.0.3` in a main run that failed after pushing its images.

## [1.0.3] - 2026-12-06

### Changed

- Route production foundation contact submissions to `bestuur@blokhutdewildert.nl`.

## [1.0.2] - 2026-12-06

### Changed

- Rebuild with `Scpp.Shared.Api.Hosting` 0.0.2: the last spans are sent when the host stops. Behaviour
  and contracts are unchanged.

## [1.0.1] - 2026-12-06

### Changed

- Rebuild with `Scpp.Shared.Gmail` 0.0.2.

## [1.0.0] - 2026-12-06

### Changed

- Internal: the Gmail sending code (OAuth token cache, sending, address check, message encoding) moved to
  the shared `Scpp.Shared.Gmail` library, which the access API now uses as well. The mail that is sent,
  the log messages and the `503` on a delivery failure are unchanged, except that a subject too long for
  one encoded word, such as a long subject from the foundation's contact form, is now folded over several
  lines so that no header line exceeds RFC 2047's 76 characters.

## [0.0.9] - 2026-12-06

### Added

- Every request has a W3C trace id, sent as the `X-Trace-Id` response header (exposed through CORS)
  and as `trace.traceId` in the body. Traces of incoming requests and outgoing HTTP calls are
  exported to Google Cloud Trace when `Telemetry:Enabled` and `Telemetry:ProjectId` are set; the
  console log shows `TraceId` and `SpanId`.
- Every response, including errors, uses the shared envelope `{ "data", "error", "trace" }` from
  `Scpp.Shared.Api.Hosting`.

### Changed

- **Breaking:** `POST /contact` answers `200` with an empty envelope instead of `204`. Problems are no
  longer `application/problem+json`: `400` is `validation-failed` with `error.fields`, a rejected
  verification is `403` `verification-failed`, and an unavailable verification or failed delivery is
  `503` `unavailable`.
- The `TraceId` property of the normalized submission log keeps its name and message template, but
  its value is now the W3C trace id (32 hex characters) instead of the ASP.NET request identifier, so it
  equals `trace.traceId` in the response.
- Logging setup moved to `Scpp.Shared.Api.Hosting`; the output is otherwise unchanged.

## [0.0.8] - 2026-12-05

### Changed

- Rebuild with the root solution, which now also contains the access API. No behaviour change.

## [0.0.7] - 2026-11-14

### Added

- Send verified contact messages through Gmail from `noreply@scpp.nl`, routing
  foundation requests to `stichting@scpp.nl` and association requests to `info@scpp.nl`.
- Activate both existing contact pages through the public `CONTACT_API_BASE_URL`
  build setting, using the Cloud Run origin.

### Changed

- Return HTTP 204 and log the normalized receipt only after Gmail accepts the
  message; delivery failures return HTTP 503 without automatic resend.

## [0.0.6] - 2026-11-14

### Changed

- Reserve a fresh image version for the release selected by shared booking frontend
  activation tooling and CI changes. The contact API HTTP behavior is unchanged.

## [0.0.3] - 2026-11-12

### Changed

- Organize the contact API into API, Domain, Infrastructure and shared Models projects, with validation, service interfaces, submission orchestration and result models inside the API project and folders matching each responsibility.
- Introduced normalized submission and result models, injectable submission and verification services, and a logging destination while preserving the HTTP contract and Turnstile verification behavior.
- Moved submission logging to `Scpp.Shared.Contact.Infrastructure.Logging.LoggingContactSubmissionSink`; the message template and named properties are unchanged. Verification debug events now use the `Scpp.Shared.Contact.Infrastructure.Verification.TurnstileVerifier` category.
- Updated solution references, architecture documentation and tests for validation, verification and submission orchestration.

## [0.0.2] - 2026-11-12

### Changed

- Move the contact endpoint from `POST /api/contact` to `POST /contact`. The old route is no longer available.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
