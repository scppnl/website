# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.1.5] - 2026-12-24

### Added

- Signing in can return to the access policy page: `return` also accepts `/beheer/toegangsbeleid`.

## [1.1.4] - 2026-12-22

### Changed

- The Google group lookup moved to the shared library `Scpp.Shared.GoogleGroups` 1.0.0, which the access API uses too.
  Permissions, answers and log fields are unchanged.

## [1.1.3] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.1.2] - 2026-12-13

### Added

- Signing in can return to one reservation of the manager page: `return` also accepts `/beheer/reserveringen/` followed by
  a lowercase UUID (`8-4-4-4-12` hexadecimal digits, the shape of a reservation id). Nothing else is accepted, so there is
  still no open redirect.

## [1.1.1] - 2026-12-13

### Changed

- Rebuilt on Scpp.Shared.Api.Hosting 1.0.0, which only has a new version number. The API is unchanged.

## [1.1.0] - 2026-12-12

### Added

- `/beheer/reserveringen`, the page where the rental team manages reservations, is a page a visitor can land on after
  signing in. Together with the frontend's `RETURN_PATHS`.

## [1.0.6] - 2026-12-12

### Added

- Signing in can return to one access request of the manager page: `return` also accepts `/beheer/toegangsaanvragen/` followed
  by exactly 20 ASCII letters and digits (an access request id). Nothing else is accepted, so there is still no open redirect.

## [1.0.5] - 2026-12-12

### Changed

- Rebuilt on api-hosting 0.0.3, which adds an `ApiResults.Error` overload with `fields`. The API is unchanged.

### Security

- Uses `Microsoft.Bcl.Cryptography` 10.0.16. The 10.0.2 that `Microsoft.IdentityModel.Tokens` 8.23.0 brings in has a known
  high severity vulnerability (GHSA-jhxf-6qff-p2jg), which failed the restore of this API.

## [1.0.4] - 2026-12-06

### Fixed

- Publish the auth API under a new image tag because CI already published `1.0.3` in a main run that failed after pushing its images.

## [1.0.3] - 2026-12-06

### Fixed

- Count the 25-group traversal limit separately for each configured Workspace security group.

## [1.0.2] - 2026-12-06

### Changed

- Rebuild with `Scpp.Shared.Api.Hosting` 0.0.2: the last spans are sent when the host stops. Behaviour
  and contracts are unchanged.

## [1.0.1] - 2026-12-06

### Changed

- Build only: the repository's root solution now holds the shared `Scpp.Shared.Gmail` library, which
  selects every API image for a rebuild, so this image gets a new tag. Behaviour and contracts are
  unchanged.

## [1.0.0] - 2026-12-06

### Fixed

- Sign-in answered `503` ("Sign-in is temporarily unavailable") for Workspace accounts that are
  not on an Enterprise or Cloud Identity Premium edition, because the group lookup used
  `memberships:searchTransitiveGroups`, which Google only allows for those editions. The API now
  reads each configured group with `groups:lookup`, `groups.get` and `memberships.list`, which work
  on every edition. Nested groups still count. A configured group that does not exist, or that has
  no Security label, grants nothing; the nested groups do not need the label.
- The group lookup stops with a `503` when it reads more than 10 pages of members of one group,
  more than 25 groups, or groups nested more than 5 deep, instead of granting or denying on
  partial data.

### Added

- The warning for a failed Google call (sign-in, `GET /auth/session`, `POST /auth/token`) names
  the call as `GoogleOperation` (`TokenExchange`, `OidcConfiguration`, `MetadataToken`,
  `GroupsLookup`, `GroupsGet` or `MembershipsList`), its HTTP status as `GoogleStatus`, and
  Google's status word, such as `PERMISSION_DENIED`, as `GoogleErrorStatus`. The body of the
  answer, emails and group names are still not logged.

## [0.0.6] - 2026-12-06

### Added

- Every request has a W3C trace id, sent as the `X-Trace-Id` response header (exposed to the
  foundation site through CORS) and as `trace.traceId` in the body. Traces of the incoming
  requests and the outgoing Google calls are exported to Google Cloud Trace when
  `Telemetry:Enabled` and `Telemetry:ProjectId` are set; the console log shows `TraceId` and
  `SpanId`.
- `GET /auth/session`, `DELETE /auth/session` and `POST /auth/token` use the shared response
  envelope `{ "data", "error", "trace" }` from `Scpp.Shared.Api.Hosting`. Errors, including
  unknown paths, wrong methods and unexpected failures, use the same shape with a stable
  `error.code`.

### Changed

- **Breaking:** the session and token payloads moved under `data`, the `401` and `403` answers
  now have an envelope body, and the `503` for an unavailable permissions lookup is an
  `unavailable` envelope instead of plain text.
- **Breaking:** `DELETE /auth/session` answers `200` with an empty envelope instead of `204`.
- Logging setup moved to `Scpp.Shared.Api.Hosting`; the output is otherwise unchanged.

`GET /`, `GET /auth/jwks` and the OAuth redirects keep their format.

## [0.0.5] - 2026-12-05

### Added

- `POST /auth/token` exchanges a valid session for a short-lived (at most five minutes, never
  longer than the session) bearer token for the APIs behind the gateway, which cannot see the
  host-only session cookie. It is an ES256 JWT (`typ` `at+jwt`) with `iss`, `aud`, `sub`,
  `email`, `name`, `permissions`, `iat`, `nbf`, `exp` and `jti`. Only `Auth:FrontendOrigin`
  may ask, the account and its permissions are checked again, and a failed group lookup
  answers `503` instead of issuing a token.
- `GET /auth/jwks` publishes the public signing keys, so those APIs verify tokens offline.
- Required settings `AUTH_TOKEN_SIGNING_KEYS` (a rotatable ring of P-256 private keys, like
  `AUTH_SESSION_KEYS`) and `Auth:Tokens:Audience` (the gateway origin). The host does not start
  without them.
- CORS allows `POST` from the listed origins.

### Changed

- `GET /auth/session` and `POST /auth/token` share one session check (`SessionReader`). The
  behaviour of `GET /auth/session` does not change.

## [0.0.4] - 2026-12-05

### Added

- `GET /auth/google?return=/toegang-aanvragen` makes a successful sign-in land on that page
  instead of `Auth:PostSignInPath`, so a page that requires a sign-in can send visitors through
  sign-in and back. Only a whitelist of pages is accepted, matched exactly: `/`, `/gebouw`,
  `/ligging`, `/tarieven`, `/reserveren`, `/contact`, `/toegang-aanvragen`, `/beheer` and
  `/beheer/toegangsaanvragen`. Any other value is ignored. The page is kept in the encrypted flow
  cookie, is checked again at the callback and is never sent to Google, and the redirect is always
  `Auth:FrontendOrigin` plus the path. The redirect to `Auth:ApiOrigin` for other hosts carries it
  over.

## [0.0.3] - 2026-11-21

### Added

- Group-based permissions. `Auth:Permissions` maps permission names to Google Workspace
  security groups; the API looks a user's groups up through the Cloud Identity Groups API as
  its own Cloud Run service account (scope `cloud-identity.groups.readonly`, role Groups
  Reader) and `GET /auth/session` returns the resulting `permissions`. Groups are looked up at
  sign-in and remembered for 10 minutes. Nothing changes without configured permissions: Google
  is not called and `permissions` is `[]`.

### Changed

- `GET /auth/session` answers `503` when the groups cannot be looked up, and the callback
  refuses the sign-in with `503`, instead of granting nothing silently.

## [0.0.2] - 2026-11-21

### Added

- `GET /auth/session` also returns the signed-in user's `name` (`null` when Google sent
  none), so the foundation site can show as whom you are signed in.
- `DELETE /auth/session` ends the session by deleting its cookie (`204`). It is
  idempotent and only accepts the `Origin` of `Auth:FrontendOrigin` (`403` otherwise).

### Changed

- Google is asked for the `profile` scope next to `openid email`; the name is kept in the
  session cookie.
- CORS allows `DELETE` as well as `GET` for the listed origins.
- Session cookies are version 2: sessions issued by 0.0.1 end once and the user signs in
  again.

## [0.0.1] - 2026-11-21

### Added

- Google Workspace sign-in for the foundation website's management area: authorization
  code flow with PKCE, `state` and `nonce` at `GET /auth/google`, finished at
  `GET /auth/google/callback`.
- Server-side ID token validation (RS256 signature from Google's JWKS, issuer, audience,
  authorized party, expiry, issue time, nonce and `email_verified`) and an exact domain
  check of both the `hd` claim and the email domain against a configured allow-list, with
  an optional per-email allow-list.
- A stateless, encrypted, HttpOnly, Secure, SameSite=Lax session cookie valid for eight
  hours, protected by a rotatable AES-256-GCM key ring, and `GET /auth/session` to read it.
- Redirects only to configured frontend URLs: `/inloggen/geen-toegang` for accounts that
  fail the access rules (without the email), `/inloggen` for failed or cancelled attempts
  and a configured post-sign-in page on success.
- Serilog logging through `ILogger<T>` with request completion events. Only the sign-in
  outcome is logged; codes, tokens, secrets, state, nonces and emails never are.
