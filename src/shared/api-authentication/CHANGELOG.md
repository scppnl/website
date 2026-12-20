# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.1] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.0] - 2026-12-13

### Changed

- README only: the access API now uses this library as well.

## [0.0.1] - 2026-12-11

### Added

- Bearer-token authentication for the APIs: offline validation of the access tokens of the auth API against its
  published keys (`AddBearerAuthentication`), the shape checks the auth API's tokens always have, and a fallback policy
  that requires a signed-in user with an e-mail address. Extracted from the access API, with the configuration section
  named by the host (for example `Booking:Auth`).
- `AddPermissionPolicy`, which adds a policy for the holders of a permission that the host's configuration names, and
  `EmailAddress()`, the signed-in user's e-mail address in lowercase.
