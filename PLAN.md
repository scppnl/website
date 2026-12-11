# PLAN: blocking in the access request flow

Pull request 3 of 4 for managing reservations. Branch `feature/access-blocking`, based on `main`.

> **Remove this file before the pull request merges.** Plans do not go to `main`: delete
> `PLAN.md` in the last commit of this branch.

## The master plan

This plan works out pull request 3 of the master plan. The master plan is on the branch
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

- [3. Blocking in the access request flow](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#3-blocking-in-the-access-request-flow): the scope of this pull request.
- [Blocking access requests](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#blocking-access-requests): all locks, one hour on each side, no override, times only.
- [Existing requests that conflict](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#existing-requests-that-conflict): decisions are not blocked.
- [Architecture](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#architecture) and [Slot documents](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#slot-documents-proposed-for-pull-request-1).
- [Open points per pull request](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#open-points-per-pull-request): this plan settles the points for pull request 3 below.

## Before you start

- **This needs pull request 1 (`feature/bookings-storage`) merged.** Merge the latest `main` into
  this branch first. Then read the booking API README's section on slot documents: it is the
  contract for what this pull request reads. Pull request 1 also made the shared library
  `src/shared/firestore`.
- **Pull request 2 may be worked on at the same time.** It changes the booking API, the auth API
  and `/beheer`, not the access API. Both pull requests bump the foundation site, so whichever
  merges second takes the next free version and resolves the changelog conflict.
- **No slots exist yet** until pull request 2 lets managers approve. The tests use fixtures for
  them, built on pull request 1's contract test.
- **Read `AGENTS.md`.** In short:
  - commit identity Michel Megens;
  - versions and changelogs for every project touched;
  - one .NET type per file;
  - no `/api` in paths;
  - logging rules.

## Scope

Projects:

- `src/foundation/access-api` (API and contracts)
- `src/apps/frontpage-foundation`
- `src/shared/firestore`, if it needs additions

No infra changes: the access API already has `roles/datastore.user` on the database and can read
`booking-slots`.

Not in this pull request:

- warnings on the management pages (pull request 4);
- anything in the booking API.

## Decisions this plan makes

These settle the master plan's open points for pull request 3. Check them in review.

1. **What a blocked period is.**
   - Each slot document is the window `[start − 1 hour, end + 1 hour)`.
   - Windows that overlap or touch are merged into one blocked period.
   - An access request conflicts when `request.start < period.end && period.start < request.end`.
     So a request that ends at exactly 07:00 for a booking that starts at 08:00 is allowed.
2. **Refusing on submit.**
   - `POST /access/requests` answers `409` with the code `period-reserved`. Nothing is stored,
     nobody is mailed and Bold is not called.
   - The error envelope stays as it is, without a list of periods: the form already has the
     blocked periods, and fetches them again after a `409`.
   - The check runs after validation and before the Bold user lookup.
   - **It fails closed.** When the slots cannot be read, the answer is `503` and nothing is stored.
3. **The blocked-periods route** is `GET /access/blocked-periods?from=yyyy-MM-dd&to=yyyy-MM-dd`.
   - Any signed-in user with an `email` may call it (the default policy). The dates are days in
     Europe/Amsterdam.
   - `to` must not be before `from`, and the range is at most two years and one day, matching the
     furthest end an access request may have. Anything else is `400` keyed `from` and `to`.
   - It answers `data: { "periods": [{ "start", "end" }] }`, with UTC instants after merging,
     sorted by start. It carries no booking id, building or renter.
4. **The access API moves onto `Scpp.Shared.Firestore`.** This pull request changes the access
   API's Firestore code anyway, so its metadata token source and Firestore settings move onto
   the shared library. Make that a mechanical move without changes in behaviour, in its own
   commit, before the blocking work.
5. **Reading slots.** The access API reads `booking-slots` with one `runQuery` over the `date`
   range that covers the period, widened by one day on each side so the hour of margin at
   midnight is caught. It never reads `booking-requests`.

## Work

### Access API

- **Shared library first:** decision 4, as a separate commit.
- **A reader for `booking-slots`:**
  - It follows pull request 1's documented shape.
  - A document of another shape is a `503` `invalid-response`, as for access requests.
  - Add a test with the same fixture as the booking API's contract test.
- **Merging:** the window and merge calculation (decision 1), with tests for:
  - one daypart and joined dayparts (ochtend + middag is 07:00–18:00);
  - ochtend + avond (two periods: 07:00–13:00 and 16:00–23:00);
  - back-to-back renters merging;
  - a booking across a summer- or winter-time change.
- **`POST /access/requests`:** add the check (decision 2), with tests that nothing is stored,
  mailed or sent to Bold on `409` and on `503`.
- **`GET /access/blocked-periods`** (decision 3). Check that the routing-table test covers it.
- **Decisions are not blocked:** `PUT /access/requests/{id}/decision` and the other management
  routes do not check blocked periods.
- **Logs** hold a failure category, never the periods together with a requester.

### Frontend (`/toegang-aanvragen`)

- **Loading:**
  - On load, fetch the blocked periods for the coming three months.
  - When the chosen period reaches past that, fetch the range it covers.
- **Showing them:**
  - Show the blocked periods as a short list under the period fields, in clubhouse time, for
    example *za 13 mrt 2027, 07:00 – 18:00*.
  - Title the list along the lines of *Het clubhuis is dan verhuurd*.
  - Show times only.
- **Overlaps:**
  - When the chosen period overlaps a blocked period, show an inline error and do not submit.
  - Handle the `409` `period-reserved` too: fetch the blocked periods again and show the same
    error.
- **When the fetch fails,** the form still works and the API has the last word. Show a quiet
  notice that the blocked periods could not be loaded.
- **Reuse the existing helpers,** `amsterdam-time.ts`, `lock-access/period.ts` and the formatting
  helpers, instead of adding new time handling.

### Documentation

- **Access API README:**
  - the new route in the endpoints table;
  - the `409` on `POST /access/requests`;
  - a section *Reservations*: what is read, how a blocked period is calculated, and that it fails
    closed;
  - the move onto the shared Firestore library.
- **The shared library's README,** if anything was added to the library.

## Tests and checks

- **Access API unit tests:**
  - window, merge and overlap;
  - the slot document contract fixture;
  - `POST` with `409`, `503` and success next to a blocked period;
  - the route's validation and answer shape, with no personal data;
  - the authorization of the new route.
- **Frontend specs:**
  - the list of blocked periods;
  - the inline error for an overlap;
  - handling of `409`;
  - a failed fetch;
  - time zones.
- **Native AOT:** publish and run the access API with Native AOT and fix any new warnings.
- **CI:** run `npm run ci:projects` and `npm run ci`.

## Versions

Bump each touched project to its next free patch version when the pull request is ready, and add
a dated changelog heading:

- the access API (1.0.10 on 2026-12-11);
- the foundation site;
- `src/shared/firestore`, if it changed.

After merging `main`, check that the image tag is still unused.

## Done when

- [ ] A member cannot submit an access request that overlaps an approved or completed reservation
      plus one hour on each side, for any lock.
- [ ] The form shows the blocked periods (times only) and explains a refusal.
- [ ] Decisions on existing requests are unchanged.
- [ ] The access API uses the shared Firestore library.
- [ ] READMEs, changelogs and versions are updated; AOT publish and CI pass.
- [ ] `PLAN.md` is deleted in the last commit.
