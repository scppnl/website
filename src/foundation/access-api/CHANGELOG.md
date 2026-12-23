# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.1.7] - 2026-12-23

### Fixed

- The test that submits two requests at once for the last place of the month no longer depends on timing. The API is unchanged from 1.1.6, whose image was never published because this test failed.

## [1.1.6] - 2026-12-22

### Added

- Access policy (Toegangsbeleid) per request category: `GET /access/policies` and `PUT /access/policies/{category}` for managers, stored in the collection `access-policies`. Every category starts as `review`, so nothing changes until a manager saves a rule.
- New requests are checked against the policy. A blocked category is `409` `category-blocked`; a request inside every rule of an `auto` category, from a member of one of its security groups and under the month limit, is created as approved and its locks are shared. Anything else is pending as before.
- `automatic: true` on a decision and its history entry when the policy approved the request.
- Mails for an automatic approval: to the requester, and to the board at most once per member per hour, or always when the locks could not be set (saying that the retry mails nobody).

### Changed

- Submitting reads the category's policy first, and answers `503` when it cannot.
- `POST /access/requests` answers a `SubmittedAccessRequestDto`: without the history and the reserved periods, and with a decision that has neither who decided nor the comment.
- A request whose period has already ended is never approved automatically, and a period that ends while the locks are shared is mailed to nobody.
- The service account needs the Workspace admin role Groups Reader before an `auto` policy can be saved.

## [1.1.5] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.1.4] - 2026-12-20

### Changed

- New Bold shares are removed by Bold a week after they end (`autoRemoveAfter: WEEK`). Existing shares are unchanged.

## [1.1.3] - 2026-12-14

### Added

- Store and return the required access request category. Validate category and venue calendar dates before external calls. Requests created before categories were introduced remain readable.
- Include the category in board notifications and decision emails. Use with foundation frontend 1.2.4 or newer.
- Accept midnight as the exclusive end of a one-day request. Preserve category names introduced by newer API versions.

## [1.1.2] - 2026-12-13

### Changed

- Mails to requesters and to the board show *Blokhut De Wildert* as the sender instead of only `noreply`. The address
  (`AccessEmail__From`) and the Reply-To are unchanged. The name is fixed in the code, so the infrastructure does not change.
- Rebuilt on Scpp.Shared.Gmail 1.0.2.

## [1.1.1] - 2026-12-13

### Changed

- Rebuilt on Scpp.Shared.Gmail 1.0.1: a mail that fails because Google refuses the OAuth credentials logs
  `oauth-rejected-invalid-grant`, `oauth-rejected-invalid-client` or `oauth-rejected-unauthorized-client` instead of only
  `oauth-rejected`. Nothing else changes.

## [1.1.0] - 2026-12-13

Works with booking API 1.2.0 and later, which reads `status`, `start` and `end` of `access-requests`.

### Added

- A pending or approved request that overlaps a rented period carries `reservedPeriods` in every answer that has an
  `AccessRequestDto`, for the managers: `start`, `end` and `bookingIds`, the ids of the reservations that make up the
  period, so the rental team can open them. `GET /access/blocked-periods` still has start and end only. Nothing is refused or changed. When the reservations cannot be read, the
  request carries `reservedPeriodsUnavailable: true` instead, so a failed check never looks like "no warnings".

### Changed

- Authentication now comes from `Scpp.Shared.Api.Authentication`, like the booking API. The settings are the same
  (`Access__Auth__*`, `Access__ManagePermission`) and a request is authenticated as before; the local copy of that code
  is gone.

## [1.0.14] - 2026-12-12

### Added

- A member cannot ask for access while the clubhouse is rented. `POST /access/requests` answers `409` `period-reserved` when
  the period overlaps a blocked period, which is a daypart that an approved or completed reservation holds from an hour
  before it starts to an hour after it ends (neighbouring dayparts and back-to-back renters are joined), for every lock.
  A request that ends exactly where a blocked period starts, or starts where it ends, is allowed. Nothing is stored,
  mailed or sent to Bold. The check runs after validation and before Bold is asked, and again when the request is
  stored: a reservation approved while Bold was being asked still refuses it. The request is created in a Firestore
  transaction that has read the slots of its period again, so Firestore does not apply the commit when a slot has
  appeared since. A commit that Firestore aborts is tried again in a new transaction, up to three times, and then the
  answer is `503`.
- It fails closed: when the slots cannot be read, or one has an unexpected shape, the answer is `503` and nothing is
  stored.
- `GET /access/blocked-periods?from=yyyy-MM-dd&to=yyyy-MM-dd` for every signed-in user: the merged blocked periods that
  overlap those days (days in Amsterdam, both included, at most 731 days from `from` to `to`), as UTC `start` and `end`
  only, never a booking id, building or renter. `400` for a range that is missing, not valid or outside 2000-01-01 to
  2999-12-31, `503` when the slots could not be read.
- The slots are the booking API's `booking-slots` documents (booking API 1.0.5 and later), which this API only reads: one
  query over the days around the period, by document id, so a slot that lacks a field is still read and refused, never
  left out. A slot whose start and end are not the hours of its daypart on that day in Amsterdam (ochtend 08:00–12:00,
  middag 12:00–17:00, avond 17:00–22:00) is refused as well. A slot past its `expiresAt` counts as gone. The service
  account already has access to the database.

### Changed

- Decisions on requests that are already stored (`PUT` and `DELETE` on `.../decision`, `PUT .../lock-access`) are not
  affected: they never look at the reservations.
- The Firestore settings, the named HTTP clients and the service account's token source come from the shared Firestore
  library (`AddFirestore("Access:Firestore")`) instead of this API's own copies. The metadata server is called with the
  library's 5 second timeout instead of 10. The store of access requests still makes its own REST calls for reading and
  deciding, and nothing in the answers changes.

## [1.0.13] - 2026-12-12

### Changed

- Rebuilt on Scpp.Shared.Firestore 0.1.0, which adds a multi-write commit and more queries the API does not use. The API is unchanged.

## [1.0.12] - 2026-12-12

### Changed

- The mail to the board about a new request links to that request (`AccessEmail:ManageUrl` and the request id) instead of the
  list. `AccessEmail:ManageUrl` is unchanged. Needs the foundation frontpage 1.0.13 or later, which serves that address.

## [1.0.11] - 2026-12-12

### Changed

- Rebuilt on api-hosting 0.0.3, which adds an `ApiResults.Error` overload with `fields`. The API is unchanged.

### Security

- Uses `Microsoft.Bcl.Cryptography` 10.0.16. The 10.0.2 that `Microsoft.IdentityModel.Tokens` 8.23.0 brings in has a known
  high severity vulnerability (GHSA-jhxf-6qff-p2jg), which failed the restore of this API.

## [1.0.10] - 2026-12-08

### Fixed

- Every share was refused by Bold with `400`, so an approval was saved but gave no access. The share request lacked
  `personalSettings`, which Bold's API reference lists as required; it is now sent as `{"notifications": false}` (the
  member is still told about the share by `sendNotifications`). The test double of Bold now refuses a share without the
  fields Bold requires, as Bold does.

### Added

- Every unsuccessful call to Bold logs one `Bold call was not successful` line with the method, the URL as sent, the
  request JSON, the status and Bold's answer (`BoldMethod`, `BoldUrl`, `BoldRequestJson`, `BoldStatus`,
  `BoldResponseJson`), cut on one line and at 4000 characters. Never a header or the key, and never the body of a 2xx
  answer. The URL of a failed user lookup holds the requester's e-mail address. A duplicate share and a share that is
  already gone are logged at Information.

## [1.0.9] - 2026-12-08

### Fixed

- When Bold refuses a call, the log now says what it answered: its HTTP status (`BoldStatus`) and the `code` of its error
  body (`BoldErrorCode`, only when it is a plain identifier), next to the failure category. Before, a refused share was only
  logged as `provider-error`, so the first approvals in production (every `POST /v2/shares` refused, no access given)
  could not be explained. Bold's message is not logged, as it can name people. A `409` from Bold that is not a duplicate of
  the share's external id is now a failed lock like any other refusal, also when its body is not JSON.

## [1.0.8] - 2026-12-08

### Added

- `POST /access/requests` first looks the requester up in Bold, by the e-mail address of the signed-in user (never one from
  the body). When Bold has no user with that address the answer is `409` `bold-user-not-found`, nothing is stored and the
  board is not mailed, so a member without a Bold account is told in the request form, before they submit. The lookup is
  read-only: nothing is written to Bold before a manager approves, and no user or invitation is ever created.

### Changed

- When Bold cannot be asked (unreachable, or it refuses the API key), or answers with several users for the address, the
  request is still stored and mailed as before (`503` only when it cannot be stored). The check when a manager approves
  still applies. The logs hold only a failure category, never an e-mail address.

### Fixed

- Repeating an approval, or revising its comment, no longer fails or makes a second share when Bold's list of shares
  leaves out external ids: the share recorded for the lock is recognised by its id while it is still listed for that
  person and door. A recorded share that is no longer listed (removed in the Bold portal) is made again.
- When the recorded share is gone and the answer to its replacement is lost, the lock stays `failed` without the gone
  id: a later withdrawal no longer deletes the gone id, hears that it is not there and records the lock as removed while
  the replacement still opens the door.
- A list from Bold (users or shares) with a `null` entry is an unusable answer (`invalid-response`), like any other: a
  submit is let through, an approval is `502` `bold-unavailable` with nothing saved, and a lock is left `failed`. It no
  longer ends in a `500`.

## [1.0.7] - 2026-12-08

### Added

- Approving an access request gives the requester access to the locks they asked for: one Bold share per
  lock, for exactly the requested period, in Dutch local time, opening only through the Bold app, with
  Bold's own notification to the member. Rejecting or withdrawing the decision, or an approval whose period
  has ended, removes the shares again. Only shares are ever created or deleted: the API never creates Bold
  users or invitations, and never touches shares it did not create (they carry an `externalId` that starts
  with `scpp-access:`).
- `AccessRequestDto.lockAccess` says per lock whether the access in Bold is `granted`, `removed` or `failed`.
  The Bold user and share ids are not exposed.
- `PUT /access/requests/{id}/lock-access` (managers, `If-Match` required, no body) brings the access in Bold in
  line with the stored decision again: the retry after a failure, also for a withdrawal.
- The requester is the Bold user in organization 142540 with their exact e-mail address. Approving a request
  of someone Bold does not know answers `409` `bold-user-not-found` (or `bold-user-ambiguous` when several
  users share the address) and saves nothing. Bold being unreachable before the decision is saved answers
  `502` `bold-unavailable` and saves nothing either.
- When the decision is saved but a share could not be set or removed, the decision stays saved, the result per
  lock is stored, and the answer is `502` `lock-access-failed`. An approval is only mailed to the requester
  once the access stands.
- Configuration: `Bold__OrganizationId`, `Bold__Devices__<lock>` for every lock, and `ACCESS_BOLD_API_KEY_JSON`
  (`{"key_id", "secret"}`, from Secret Manager). The host does not start without them.

- A stored request whose period starts or ends in the hour that occurs twice when summer time ends cannot be
  approved (`409` `period-not-supported`, nothing saved), and submitting one is a `400` on `start` or `end`:
  Bold takes local times without an offset and cannot tell the two moments apart.
- Approving for another Bold user than the one the request's shares were made for is refused (`409`
  `bold-user-changed`, nothing saved) until a rejection or withdrawal has removed the old access.
- A decision that another manager replaced while the shares were being brought in line answers `412` and is not
  mailed.
- Bold calls run under a time budget (locks in parallel, about 12 seconds; the user lookup about 6), so a slow
  Bold ends in `lock-access-failed` or `bold-unavailable` within Cloud Run's 30-second limit.
- When a lost answer leaves it unclear whether a share was made and the list shows a share without an
  `externalId` on that door, the lock stays `failed` instead of being recorded as removed.

### Changed

- The Bold user is stored before the first share is made, also for an approval decided before Bold existed.
- A retry that finds nothing to change checks that the request did not move on meanwhile.
- The decision's Firestore write also stores `lockAccess`, so the update mask of a decision lists it.

## [1.0.6] - 2026-12-08

### Changed

- **Breaking:** the access requests moved from `/access-requests` to `/access/requests`
  (`/access/requests/{id}` and `/access/requests/{id}/decision` follow). Everything the access API serves now
  sits below `/access`, so future resources such as `/access/locks` fit beside them. `/access-requests` is gone and
  answers `404`; the `Location` header of a new request uses the new path. The permission `access-requests.manage` and
  the Firestore collection keep their names.

## [1.0.5] - 2026-12-06

### Fixed

- Publish the access API under a new image tag because CI already published `1.0.4` in a main run that failed after pushing its images.

## [1.0.4] - 2026-12-06

### Changed

- Send production new-request notifications to `bestuur@blokhutdewildert.nl` and use it as the
  reply address for decision emails.

## [1.0.3] - 2026-12-06

### Added

- Every `AccessRequestDto` carries a `revision`: the version of the request the answer shows.

### Changed

- **Breaking:** `PUT` and `DELETE /access-requests/{id}/decision` need the `revision` the manager saw in
  `If-Match` (one quoted strong entity tag). Without it they answer `428` `precondition-required`; when the
  request changed since they answer `412` `precondition-failed` and write nothing. Before, a stale screen
  could overwrite a colleague's decision, and an old Undo could withdraw a later one. The foundation site
  is updated in the same release.
- **Breaking:** `DELETE /access-requests/{id}/decision` answers with the updated request (and its new
  `revision`) instead of an empty envelope, so a caller does not have to read the request again.
- A change that Firestore refuses because the request was written in between is a `412` at once, where it
  was read again and retried up to three times and then answered with `409`. A `409` after saving still means
  the email notifier could not confirm the final decision.
- CORS allows the `If-Match` header.
- Rebuild with `Scpp.Shared.Api.Hosting` 0.0.2: the last spans are sent when the host stops.

## [1.0.2] - 2026-12-06

### Added

- E-mail for access requests, sent through Gmail as `noreply@blokhutdewildert.nl` with the shared
  `Scpp.Shared.Gmail` library.
  - `PUT /access-requests/{id}/decision` with `notify: true` mails the requester the decision once it
    is stored, in Dutch, with `stichting@scpp.nl` as Reply-To. A revision gets its own subject.
    A Firestore claim keeps concurrent saves from mailing the same revision twice.
  - Gmail acceptance is recorded on that revision's history entry, even after a revision or withdrawal.
    A save superseded during sending returns `409`. A confirmed failure leaves the decision standing
    with `notified: false` and allows another `PUT` with `notify: true` to retry.
  - `POST /access-requests` can mail the board (`stichting@scpp.nl`) once per signed-in member
    per UTC hour, with a link to the manager page. All valid requests are still stored.
  - Logs hold the request id, the kind of mail and Gmail's message id or the failure category, never
    addresses, names or texts.
- Settings `AccessEmail__From`, `AccessEmail__ReplyTo`, `AccessEmail__BoardTo`, `AccessEmail__ManageUrl`
  and the secret `ACCESS_GMAIL_OAUTH_JSON`. The host does not start without them.

## [1.0.1] - 2026-12-06

### Changed

- Build only: the repository's root solution now holds the shared `Scpp.Shared.Gmail` library, and
  the Nx project depends on it, so this image is rebuilt under a new tag. The API does not use the
  library yet; behaviour and contracts are unchanged.

## [1.0.0] - 2026-12-06

### Changed

- Documentation only: the manager page of the foundation site now uses these endpoints, so the guide
  no longer lists it as missing. Behaviour and contracts are unchanged.

## [0.0.4] - 2026-12-06

### Added

- Every request has a W3C trace id, sent as the `X-Trace-Id` response header (exposed through CORS)
  and as `trace.traceId` in the body. Traces of incoming requests and outgoing HTTP calls are
  exported to Google Cloud Trace when `Telemetry:Enabled` and `Telemetry:ProjectId` are set; the
  console log shows `TraceId` and `SpanId`.
- Every JSON response uses the shared envelope `{ "data", "error", "trace" }` from
  `Scpp.Shared.Api.Hosting`. Errors, including `401` and `403` from bearer authentication (which keep
  `WWW-Authenticate`), unknown paths, wrong methods and unexpected failures, have the same shape with a
  stable `error.code` (`unauthorized`, `forbidden`, `not-found`, `conflict`, `unavailable`, …).

### Changed

- **Breaking:** the request and list payloads moved under `data`, and problems are no longer
  `application/problem+json`: validation errors are `error.fields` (was `errors`), and the bare `404`
  of `GET /access-requests/{id}` and the decision endpoints now has an envelope body.
- **Breaking:** `DELETE /access-requests/{id}/decision` answers `200` with an empty envelope instead of `204`.
- Logging setup moved to `Scpp.Shared.Api.Hosting`; the output is otherwise unchanged.

## [0.0.3] - 2026-12-06

### Added

- `GET /access-requests?status=` lists the requests, soonest `start` first, optionally of one status
  (`pending`, `approved`, `rejected`; another value is a `400` keyed `status`). `GET /access-requests/{id}`
  returns one request, or `404`. Managers only.
- `PUT /access-requests/{id}/decision` approves or rejects a request and `DELETE` takes the
  decision back (the request is pending again). The decision, its `history` entry (`revised` when it
  replaces an earlier decision, `withdrawn` for a withdrawal) and the status are stored; who
  decided comes from the token. Repeating the same decision is a no-op, a comment is at most 1000
  characters, and `notify` is accepted but nothing is sent yet, so `notified` is `false`.
- Authorization: a manager cannot decide on, or withdraw the decision on, their own request (`403`),
  and only members of the group behind the `access-requests.manage` permission
  (`stichting@scpp.nl`) can manage. An id that is not one the API generates is a `404` without a
  Firestore call, and a request whose retention has ended counts as gone.
- Decisions are written with Firestore's `updateTime` precondition, so two managers deciding at once
  cannot overwrite each other: the API reads again and retries, then answers `409`.
- A test walks the routing table and fails for any route that is neither the smoke check nor
  `POST /access-requests` and lacks the manage policy.

### Security

- Tokens are checked more strictly: they must name a `kid` of a published key (no trying every key),
  have exactly one audience, `sub`, `jti` and `iat` (not in the future), and live at most five
  minutes, like the auth API's. A refused token is `401` and only the reason category is logged.
- Only P-256 ES256 signing keys with a `kid` are taken from the auth API's key set.
- An empty `email` claim no longer counts as an e-mail address (`403`).

### Changed

- `501` is gone: every route is written. Firestore failures are `503`, and a document that does not
  have the stored shape is a `503` (`invalid-response`) rather than read leniently.

## [0.0.2] - 2026-12-05

### Added

- `POST /access-requests` creates a request. Any signed-in user may submit; the requester
  (`email`, and `name` when the session has one) comes from the bearer token, never from the body.
  The API validates the body (at least one lock, each only once; `start` not more than five
  minutes in the past; `end` after `start` and at most two years ahead; a reason of 10 to 500
  characters), sets `submittedAt` and the `status` (`pending`), starts the `history` with a
  `submitted` entry, and answers `201` with `Location` and the request, `400` with the problems per
  field, or `503` when it could not be stored.
- Requests are stored in the `access-requests` collection of the project's Firestore database
  through its REST API, with the Cloud Run service account's token from the metadata server. Each
  document carries `expiresAt`, three months after `end`, which the Firestore TTL policy uses to
  delete it. Required setting `Access:Firestore:ProjectId`; `Access:Firestore:EmulatorHost`
  points Development at a local emulator.
- A token without an `email` claim is `403` on every route.

### Changed

- **Breaking, not yet used by any client:** `start` and `end` of a submission are timestamps with an
  offset (`2026-12-28T16:00:00Z`), not local `YYYY-MM-DDTHH:mm` times; a time without an offset is
  a `400`. Timestamps in responses are UTC with a `Z`.
- `AccessRequestDto` follows the stored schema: `requester` (`email`, `name`), `decision`
  (`outcome`, `by`, `at`, `comment`, `notified`; left out while pending) and `history` entries with
  a `by` person replace `name`, `email`, `decidedBy`, `decidedAt`, `comment` and `notified`.

## [0.0.1] - 2026-12-05

### Added

- The access API (toegangsverzoeken) as a .NET 10 Native AOT minimal API with its contracts
  library and unit tests.
- Bearer authentication with the short-lived ES256 tokens of the auth API (`POST /auth/token`),
  validated offline against `GET /auth/jwks`: issuer, audience, `alg`, `typ`, lifetime and
  signature are checked, and the keys refresh when an unknown `kid` appears.
- Authorization: every route requires a signed-in user; the management routes also require the
  permission named by `Access:ManagePermission` (default `access-requests.manage`).
- RESTful routes `POST /access-requests`, `GET /access-requests`, `GET /access-requests/{id}`,
  `PUT /access-requests/{id}/decision` and `DELETE /access-requests/{id}/decision`. They
  answer `501` (`application/problem+json`) until the request handling is written, but
  authentication, authorization, contracts and result types are final.
- `GET /` answers `Access API` for the deployment smoke check.
- Serilog request and application logging, and CORS for the configured origins.
