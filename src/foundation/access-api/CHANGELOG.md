# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
