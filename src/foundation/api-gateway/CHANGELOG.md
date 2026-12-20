# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.2] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.1] - 2026-12-08

### Added

- A test that an answer of the upstream with status `502` passes through unchanged: status, body, trace id and CORS headers.
  The access API uses `502` with code `lock-access-failed` for "the decision is saved, but Bold is not in line yet", and the
  site tells that apart from an unreachable API by that code. No behaviour changed.

## [1.0.0] - 2026-12-08

### Changed

- **Breaking:** the gateway forwards `/access` and everything below it to the access API instead of
  `/access-requests`, so `/access/requests` works now and later `/access/...` resources need no gateway change.
  `/access-requests` answers `404`.

## [0.0.3] - 2026-12-06

### Changed

- **Breaking:** the gateway's own errors (`404` for an unknown path, `500` for a misconfigured
  upstream, `502` for an unreachable API) are `application/json` envelopes
  `{ "data": null, "error": { "status", "code", "message" }, "trace": { "traceId" } }` with an
  `X-Trace-Id` header, instead of plain text. The trace id is that of a valid `traceparent`, else a
  random one. Answers of the APIs still pass through untouched.
- The gateway's own errors carry `Access-Control-Allow-Origin` (for the sites in the new
  `ALLOWED_ORIGINS` setting, which must equal the APIs' CORS origins) and
  `Access-Control-Expose-Headers: X-Trace-Id`, so a site can read their status, body and trace id.

## [0.0.2] - 2026-12-05

### Added

- `/access-requests` (and everything below it) is forwarded to the access API, through the new
  `ACCESS_API_ORIGIN` variable. The `Authorization` header is forwarded like every other header,
  so the access API sees the caller's bearer token; the `Cookie` header is still dropped.
- The deployment smoke check also sends a CORS preflight for `/access-requests`.

## [0.0.1] - 2026-12-05

### Added

- A Cloudflare Worker that serves the contact and booking APIs from one hostname by
  forwarding `/contact` and `/bookings` to their Cloud Run services.
