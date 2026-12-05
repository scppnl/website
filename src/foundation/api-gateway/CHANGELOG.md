# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
