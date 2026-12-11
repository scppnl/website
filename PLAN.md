# PLAN: conflict warnings on both management pages

Pull request 4 of 4 for managing reservations. Branch `feature/access-conflict-warnings`, based
on `main`.

> **Remove this file before the pull request merges.** Plans do not go to `main`: delete
> `PLAN.md` in the last commit of this branch.

## The master plan

This plan works out pull request 4 of the master plan. The master plan is on the branch
`plan/master-reservations`, in `docs/plans/reservations/master-plan.md`
([on GitHub](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md)).
Read it without checking it out, so that it never ends up in this branch:

```sh
git fetch origin plan/master-reservations
git show origin/plan/master-reservations:docs/plans/reservations/master-plan.md
```

The master plan's decisions win. If this plan and the master plan disagree, or the code on `main`
no longer fits this plan, stop and ask instead of improvising. The relevant sections of the
master plan:

- [4. Conflict warnings on both management pages](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#4-conflict-warnings-on-both-management-pages): the scope of this pull request.
- [Existing requests that conflict](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#existing-requests-that-conflict): warn, never change anything automatically.
- [Blocking access requests](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#blocking-access-requests): what a blocked period is.
- [Management](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#management) and [Architecture](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#architecture): the servers work out the warnings, which must work for a manager without `access-requests.manage`.
- [Open points per pull request](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#open-points-per-pull-request): this plan settles the points for pull request 4 below.

## Before you start

- **This needs pull requests 2 (`feature/bookings-management`) and 3 (`feature/access-blocking`)
  merged.** Merge the latest `main` into this branch first.
- **Read the contracts this work builds on:**
  - the booking API README: storage, slot documents and the management routes;
  - the access API README: the *Reservations* section from pull request 3, with its blocked-period
    calculation.
- **Read `AGENTS.md`.** In short:
  - commit identity Michel Megens;
  - versions and changelogs for every project touched;
  - one .NET type per file;
  - no `/api` in paths;
  - logging rules.

## Scope

Projects:

- `src/foundation/access-api` (API and contracts)
- `src/foundation/booking-api` (API and contracts)
- `src/apps/frontpage-foundation`
- `src/shared/api-authentication`, if it needs changes

No infra changes are expected (see decision 1).

## Decisions this plan makes

These settle the master plan's open points for pull request 4. Check them in review, above all
decision 1, which departs from the master plan's preferred design.

1. **The booking API reads `access-requests` directly, with a field mask. No new collection.**
   - The master plan preferred a separate collection of access periods, mirroring `booking-slots`.
     This plan does not add one, for three reasons:
     - It would not be a security boundary. Both APIs' service accounts can read the whole
       database (`roles/datastore.user` on `(default)`).
     - It would need the access API's store to write two documents atomically, which it does not
       do today.
     - It would need a backfill for the requests that already exist.
   - Instead, the booking API runs two `runQuery` calls on `access-requests`: `status == pending`
     and `status == approved`. Equality filters need no composite index.
   - Each query has a `select` of only `start`, `end` and `status`. The document id comes with
     every result.
   - Requests whose `end` has passed are left out in memory.
   - No name, e-mail address or reason ever reaches the booking API.
   - The access API README documents these three fields as read by the booking API, as a contract,
     and a test in each API pins the shape.
2. **The blocked-period calculation exists twice.** Each API needs it, and there is no shared
   project for foundation domain code.
   - The access API keeps the version from pull request 3, and the booking API gets the same
     calculation.
   - Both APIs test it against one set of cases, the same in both test projects.
   - If the copy turns out to be larger than a small class, stop and propose a shared library
     instead.
3. **The shape of the warnings.**
   - **`AccessRequestDto` gets `reservedPeriods`:** the merged blocked periods (`start`, `end`)
     that overlap the request. It is filled for `pending` and `approved` requests only, and left
     out otherwise.
   - **`BookingDto` gets `accessConflicts`:** `[{ "requestId", "status", "start", "end" }]` for
     the `pending` and `approved` access requests that overlap the booking's blocked periods. It
     is filled for `approved` and `completed` bookings only, and left out otherwise.
   - Nothing personal goes into either.
   - Both are computed when a request or booking is read (list, get, and the answers to changes),
     so a warning appears as soon as an approval makes it true.
4. **The access API moves onto `Scpp.Shared.Api.Authentication`.** Pull request 2 created the
   library. Move the access API onto it here, as a mechanical move without changes in behaviour,
   in its own commit, before the warning work.
5. **Links between the pages.**
   - A conflict on a reservation links to the access request only for users with
     `access-requests.manage`; everyone else sees the period and status only.
   - If `/beheer/toegangsaanvragen` cannot open a request from its URL yet, add that, by query
     parameter or route parameter, following what the page already does for selection.
   - Do the same for `/beheer/reserveringen`, so a warning on an access request can link to the
     reservation for users with `bookings.manage`.

## Work

### Access API

- **Shared authentication library first:** decision 4, as a separate commit.
- **`reservedPeriods`:** compute it for listed and single requests.
  - Read the slots once per answer: one `runQuery` over the date range that covers all requests
    in the answer, widened by one day on each side.
  - Reuse pull request 3's window and merge code.
- **Contracts:** add `reservedPeriods` to the contracts and the frontend's DTO mapping.
- **Failure:** decide and document what happens when the slots cannot be read. Proposed: the list
  still answers, without warnings, and with a flag (for example `reservedPeriodsUnavailable:
  true`), so a failed check never looks like "no conflicts". Check this choice in review.

### Booking API

- **Reading access requests:** the field-mask reader of `access-requests` (decision 1), with a
  contract test.
- **`accessConflicts`:** compute it for `approved` and `completed` bookings in list, get and change
  answers, with the same failure rule as the access API (the warning cannot silently disappear).
- **The blocked-period calculation,** with the shared test cases (decision 2).

### Frontend

- **`/beheer/toegangsaanvragen`:**
  - A warning icon or text in the row of each request with `reservedPeriods`.
  - In the detail panel, the overlapping periods in clubhouse time, with a link to the
    reservation when the user has `bookings.manage`.
  - The text says the clubhouse is rented then and that the request was made or approved before
    the reservation, for example *Let op: het clubhuis is in deze periode verhuurd*.
- **`/beheer/reserveringen`:**
  - The same pattern for `accessConflicts`: period, status (*aangevraagd* or *goedgekeurd*), and
    a link only with `access-requests.manage`.
- **Checks unavailable:** when the server reports that a check could not be done, show a quiet
  notice.
- **Approving is never blocked by a warning.** Both pages keep their actions as they are.

### Documentation

- **Access API README:**
  - `reservedPeriods`;
  - the fields the booking API reads (a contract);
  - the move onto the shared authentication library.
- **Booking API README:** `accessConflicts`, and that the booking API reads the three fields of
  `access-requests`.

## Tests and checks

- **Unit tests in both APIs:**
  - the overlap cases, the same set in both;
  - a warning on the boundary (touching windows do not conflict);
  - only the right statuses carry warnings;
  - the failure flag;
  - no personal data in the booking API's reads or answers.
- **Contract tests** for the `access-requests` fields and the `booking-slots` shape.
- **Frontend specs:**
  - the warnings in the list and the detail panel on both pages;
  - links per permission;
  - the notice when checks were unavailable;
  - opening an item from the URL.
- **Native AOT:** publish and run both APIs with Native AOT and fix any new warnings.
- **CI:** run `npm run ci:projects` and `npm run ci`.

## Versions

Bump each touched project to its next free patch version when the pull request is ready, and add
a dated changelog heading:

- the access API;
- the booking API;
- the foundation site;
- `src/shared/api-authentication`, if it changed.

After merging `main`, check that the image tags are still unused.

## Done when

- [ ] An access request that overlaps an approved or completed reservation shows a warning, and so
      does the reservation, also for a manager who has only one of the two permissions.
- [ ] Nothing changes automatically, and approving is never blocked by a warning.
- [ ] A failed check is visible as such, never as "no conflicts".
- [ ] The access API uses the shared authentication library.
- [ ] READMEs, changelogs and versions are updated; AOT publish and CI pass.
- [ ] `PLAN.md` is deleted in the last commit.
