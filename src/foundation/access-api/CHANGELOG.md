# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
