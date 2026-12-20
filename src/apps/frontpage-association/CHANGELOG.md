# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.3] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.2] - 2026-12-13

### Changed

- Enable the registration form's fields and validation in production. Submitting stays disabled.
  The page no longer shows a notice or the Google Form link while submission is unavailable.

## [1.0.1] - 2026-12-13

### Added

- Add the prerendered membership registration page with Dutch validation and conditional bank fields.
  The page links to the current Google Form while the new submission flow is disabled.

## [1.0.0] - 2026-12-13

First stable version. The version number is the only change: nothing in the code or the contract differs from 0.0.3.

## [0.0.3] - 2026-12-06

### Changed

- Read field errors of the contact form from `error.fields` of the shared API response envelope
  (`{ "data", "error", "trace" }`), with the old `errors` of `application/problem+json` as a
  fallback so the site can be released before the contact API. A successful answer is now `200`
  with an empty envelope instead of `204`; the site ignores the body. A new `api/api-response.ts`
  holds the helpers.

## [0.0.2] - 2026-11-12

### Changed

- Submit contact requests to `/contact` instead of `/api/contact` on the configured API origin.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
