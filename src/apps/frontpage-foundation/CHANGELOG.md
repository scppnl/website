# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.1] - 2026-12-05

### Changed

- Require a sign-in for the lock access request form at `/toegang-aanvragen`. Visitors who are not
  signed in, or whose sign-in cannot be checked, go to `/inloggen` and come back to the form after
  signing in with Google; the sign-in is checked in the browser, so the prerendered page only shows
  a short check message and no form. `/inloggen?return=<page>` takes the visitor back to any page of
  the site after signing in, not only this one (`RETURN_PATHS` lists them, and a test fails when a
  route is missing from it). Needs the auth API's `return` parameter. It also needs the
  auth API on the same site as the website: without it nobody can reach the form. The page only
  hides the form: the API that receives the requests must check the session too.

## [0.1.0] - 2026-12-05

### Added

- Add the lock access request form at `/toegang-aanvragen`: choose locks, a period and a
  reason, with validation and a confirmation screen. Public, `noindex` and unlinked for now;
  submitting is simulated until the API and sign-in exist.
- Add the **Toegangsaanvragen** management page at `/beheer/toegangsaanvragen`: filter the access
  requests by status, search and lock, open one, and approve or reject it with a comment, one
  request or a person's whole series at once (showing the overlaps of every request in it), with
  undo. It shows example data, sends no e-mail and says so; saving
  decisions, sign-in checks and the decision e-mail come with the API. `/beheer` redirects to it.
- Show on `/inloggen` as whom you are signed in (name and email) with **Ander account
  kiezen** and **Uitloggen**, using the auth API's session endpoints. It needs the auth API
  on the same site as the website; otherwise the page keeps offering sign-in.
- Protect the `/beheer` pages with the sign-in: they show a placeholder until the session is
  known, send anyone who is not signed in to `/inloggen`, and offer a retry when the auth API
  cannot be reached. The management header shows who is signed in and has an **Uitloggen**
  button, and `/inloggen` links to **Naar beheer**. This only hides the pages: the APIs behind
  them must enforce access.
- Show who is signed in on the public pages. From 68.75rem the header has an account button
  (initials and first name) whose dropdown shows the name and e-mail address, links to
  **Naar beheer** and has **Uitloggen**. On phones and tablets the same account card sits in the
  open menu above **Reserveer nu**, and the bar is unchanged. The footer link changes from
  **Inloggen** to **Naar beheer** while signed in. Visitors who are not signed in see nothing new.
- Protect booking submissions with a separate Turnstile widget and fresh-token
  retries; preserve form input on failure and keep pricing usable when unavailable.

### Changed

- Fail the build when `AUTH_API_BASE_URL` is a `run.app`, `workers.dev` or `pages.dev` host:
  the session cookie never reaches the site from there, so `/inloggen` could not show who is
  signed in. Use `https://auth.blokhutdewildert.nl`.
- Show the rejected value when an API base URL variable is not a valid HTTPS origin, so a
  failed website build says what to fix (credentials are masked).
- Tell "nobody is signed in" (401) apart from "the auth API failed" on `/inloggen`, which now
  says it could not check instead of offering sign-in as if nothing were wrong.

### Removed

- Remove the deposit (borg) from the rates page, price calculation, total bar and
  payment timeline; the rent is the full amount.

## [0.0.2] - 2026-11-12

### Changed

- Submit contact requests to `/contact` and booking requests to `/bookings`, removing the `/api` prefix from both API paths.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
