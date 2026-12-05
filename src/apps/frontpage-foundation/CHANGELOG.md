# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- Require a sign-in for the lock access request form at `/toegang-aanvragen`. Visitors who are not
  signed in go to `/inloggen` and come back to the form after signing in with Google; the sign-in
  is checked in the browser, so the prerendered page only shows a short check message and no
  form. Needs the auth API's `return` parameter. It also needs the auth API on the same site as
  the website: without it nobody can reach the form. The page only hides the form: the API that
  receives the requests must check the session too.

### Added

- Add the lock access request form at `/toegang-aanvragen`: choose locks, a period and a
  reason, with validation and a confirmation screen. Public, `noindex` and unlinked for now;
  submitting is simulated until the API and sign-in exist.
- Add the **Toegangsaanvragen** management page at `/beheer/toegangsaanvragen`: filter the access
  requests by status, search and lock, open one, and approve or reject it with a comment, one
  request or a person's whole series at once (showing the overlaps of every request in it), with
  undo. It shows example data, sends no e-mail and says so, and is not protected yet; saving
  decisions, sign-in checks and the decision e-mail come with the API. `/beheer` redirects to it.
- Show on `/inloggen` as whom you are signed in (name and email) with **Ander account
  kiezen** and **Uitloggen**, using the auth API's session endpoints. It needs the auth API
  on the same site as the website; otherwise the page keeps offering sign-in.
- Protect booking submissions with a separate Turnstile widget and fresh-token
  retries; preserve form input on failure and keep pricing usable when unavailable.

### Removed

- Remove the deposit (borg) from the rates page, price calculation, total bar and
  payment timeline; the rent is the full amount.

## [0.0.2] - 2026-11-12

### Changed

- Submit contact requests to `/contact` and booking requests to `/bookings`, removing the `/api` prefix from both API paths.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
