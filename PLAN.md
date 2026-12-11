# PLAN: store bookings and show availability

Pull request 1 of 4 for managing reservations. Branch `feature/bookings-storage`, based on `main`.

> **Remove this file before the pull request merges.** Plans do not go to `main`: delete
> `PLAN.md` in the last commit of this branch.

## The master plan

This plan works out pull request 1 of the master plan. The master plan is on the branch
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

- [1. Store bookings and show availability](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#1-store-bookings-and-show-availability): the scope of this pull request.
- [Reservation statuses](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#reservation-statuses), [One renter at a time](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#one-renter-at-a-time) and [Availability on `/reserveren`](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#availability-on-reserveren).
- [Data](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#data), [Architecture](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#architecture) and [Slot documents](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#slot-documents-proposed-for-pull-request-1).
- [Open points per pull request](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#open-points-per-pull-request): this plan settles the points for pull request 1 below.

## Before you start

- This pull request depends on nothing. Pull requests 2 and 3 build on it, so its storage and
  slot formats are contracts: document them in the booking API's README.
- Read `AGENTS.md`. In short:
  - commit identity Michel Megens;
  - a patch bump and a dated changelog heading for every project touched;
  - one .NET type per file;
  - no `/api` in paths;
  - no new log fields with contact or booking details.
- Merge the latest `main` into this branch before you start and again before the pull request.

## Scope

Projects:

- `src/foundation/booking-api` (API and contracts)
- `src/apps/frontpage-foundation`
- a new shared library `src/shared/firestore`
- `infra/production`

Not in this pull request:

- authentication and management routes, and writing slot documents (pull request 2);
- anything in the access API (pull requests 3 and 4).

## Decisions this plan makes

These settle the master plan's open points for pull request 1. Check them in review.

1. **A shared Firestore library.** Create `src/shared/firestore` (`Scpp.Shared.Firestore`) with
   what the booking API needs and the access API already has:
   - the metadata-server token source with its cache;
   - the project and emulator settings;
   - small REST helpers: get a document, run a query, create with `currentDocument.exists=false`,
     and patch with an `updateTime` precondition.

   Model it on `access-api/src/.../Google` and `Configuration/FirestoreSettings.cs`, and keep it
   Native AOT safe. Only the booking API uses it in this pull request. The access API moves onto
   it in pull request 3, which changes the access API's Firestore code anyway; doing it here would
   collide with that work.
2. **The answer to `POST /bookings`** becomes `201` with `Location: /bookings/{id}` and
   `data: { "id", "status": "requested" }`. The frontend accepts both `200` and `201`, so the
   order in which the API and the site deploy does not matter.
3. **Retries do not create duplicates.**
   - The form sends a `submissionId`: a lowercase UUID, made once per filled-in form and kept
     across retries. It is made anew after a success, or when the form changes after a failure.
   - The API uses it as the document id and creates the booking with
     `currentDocument.exists=false`.
   - If the document already exists with the same booking and renter fields, the request is a
     retry. The mail to the rental team is sent again if it was not accepted before, and the
     answer is the same `201`.
   - If the existing document has different content, the answer is `409` `submission-conflict`.
4. **The order in `POST /bookings`:**
   1. validate;
   2. verify Turnstile;
   3. check the slots (`409` `slot-unavailable`);
   4. store (`503` if that fails, and nothing is mailed);
   5. mail the rental team;
   6. mark the booking `teamNotified: true`;
   7. log the receipt.

   When the mail fails, the answer is `503` as it is today, and the booking stays stored with
   `teamNotified: false`. The form's retry (same `submissionId`, new Turnstile token) sends the
   mail again. Until pull request 2 ships, the mail is the team's only notice of a booking, so a
   failed mail must still fail the request.
5. **Slot documents** follow the master plan, except that they carry no `status`: a slot document
   exists exactly while its booking is `approved` or `completed`. This pull request defines and
   reads them. Pull request 2 writes them (on approval) in one `:commit` with the booking update.
6. **The availability route** is `GET /bookings/availability?from=yyyy-MM-dd&to=yyyy-MM-dd`.
   - It is anonymous. `to` must not be before `from`, and the range is at most 92 days inclusive.
     Anything else is `400` `validation-failed`, keyed `from` and `to`.
   - It answers `data: { "from", "to", "taken": [{ "date", "daypart" }] }`, sorted by date and
     then daypart, with `Cache-Control: no-store`.
   - It never answers with a booking id, renter, building or status.

## Work

### Storage (booking API)

- Store each booking as a document in `booking-requests/{id}`:
  - `id`;
  - `status` (`requested`);
  - `source` (`form`);
  - `renter`: `name`, `organisation`, `email` and `phone`;
  - the rental: `building`, `groupType`, `date` (`yyyy-MM-dd`), `dayparts` (in day order), `guests`
    and `remarks`;
  - `submittedAt`;
  - `history`: one `submitted` entry;
  - `teamNotified`;
  - `expiresAt`.
- **`expiresAt`** is three months after the booking's date, at the end of that day in
  Europe/Amsterdam. Write the calculation so pull request 2 can reuse it, because rejected and
  cancelled bookings expire three months after the decision instead.
- **Status names on the wire** are `requested`, `approved`, `completed`, `rejected` and `cancelled`.
  Use a strict string enum like the access contracts' `StrictStringEnumConverter`.
- **`revision`** is the document's `updateTime`, as in the access API. It is ready for the
  `If-Match` checks in pull request 2.
- **A document that does not have the shape this API writes** is a `503` `invalid-response`; the
  API does not guess at it.
- **Logging** follows `AGENTS.md`:
  - The existing receipt log keeps its fields and gains the booking id.
  - Storage failures are logged by category only.

### Slot documents (booking API)

- **Shape:** `booking-slots/{yyyy-MM-dd}-{daypart}` (for example `2027-03-13-ochtend`) with
  `bookingId`, `date`, `daypart`, `start` and `end` (Firestore timestamps of the daypart in
  Europe/Amsterdam time) and `expiresAt` (the booking's).
- **Reading:** one `runQuery` with a range filter on `date`. That needs a single-field index only,
  which Firestore creates itself.
- **Documentation:** document the shape in the README as a contract. The access API reads these
  documents from pull request 3 on, so add a test that fails when the shape changes.

### Refusing taken dayparts (booking API)

- `POST /bookings` reads the slots of the booking's date. When one of its dayparts is held, the
  answer is `409` `slot-unavailable` with `error.fields.dayparts`. Nothing is stored or mailed.
- This check does not lock anything: a slot can still be taken after it. That is fine, because a
  `requested` booking holds nothing and pull request 2's approval is the real guard.

### Availability (booking API)

- **The route:** `GET /bookings/availability` as described under decision 6.
- **CORS:** allow `GET` next to `POST`.
- **Tests:** they must prove that the answer contains no personal data.

### Frontend (`/reserveren`)

- **When the date changes,** fetch availability for that date in the browser (the page is
  prerendered).
- **Taken dayparts** are shown as *Niet beschikbaar* and cannot be ticked. A ticked daypart that
  turns out to be taken is unticked, with a short message.
- **If availability cannot be fetched,** the form still works. The API has the last word.
- **The answers to `POST /bookings`:**
  - Accept `201` as well as `200`.
  - Handle `409` `slot-unavailable`: mark those dayparts and refresh availability.
  - Handle `409` `submission-conflict` with a general message.
- **The `submissionId`** is handled as described under decision 3.
- **Check the token interceptor.** `accessTokenInterceptor` adds a bearer token to every call
  below `ACCESS_API_BASE_URL`. If `BOOKING_API_BASE_URL` is the same gateway origin, public
  booking calls get a token too, and an anonymous visitor's call fails. Check this, and test
  that `POST /bookings` and the availability call work without a session. If they don't, make
  the token opt-in per request (an `HttpContextToken` set by the access services). Pull request
  2 then opts in for the management calls.

### Infra

- Add `booking-slots` to `firestore_ttl_collections` in `infra/production/firestore.tf`.
- Add the booking API's Firestore setting (for example `Booking__Firestore__ProjectId =
  local.project_id`) to `infra/production/apis.tf`.
- **Deploy order:** the setting is required at startup, so Terraform must be applied before the
  new image is deployed. Follow `infra/README.md` and describe the order in the pull request.

### Documentation

- **Booking API README:** it no longer says that nothing is stored. Add storage, slot documents,
  the availability route, the new answers and the deploy order.
- **`infra/README.md`:** update the Firestore section.
- **New shared library:** give it a README and a `CHANGELOG.md`.

## Tests and checks

- **Booking API unit tests:**
  - validation;
  - the order of steps (nothing is stored when Turnstile or the slot check fails);
  - a retry with the same `submissionId`, with and without the earlier mail accepted;
  - `submission-conflict`;
  - `slot-unavailable`;
  - availability ranges and its answer shape;
  - the slot document contract;
  - `expiresAt`.
- **Shared library tests** for the token cache, the settings and the preconditions.
- **Frontend specs** for taken dayparts, a failed availability call, `submissionId` handling and
  the new answers. Also an anonymous visitor submitting without a token.
- **Native AOT:** publish and run the booking API with Native AOT and fix any new trimming or AOT
  warnings (see `AGENTS.md`).
- **CI:** run `npm run ci:projects` and `npm run ci` (README, *Local checks*).

## Versions

Bump each touched project to its next free patch version when the pull request is ready, and add
a dated `CHANGELOG.md` heading for it:

- booking API (1.0.4 on 2026-12-11);
- foundation site (1.0.10);
- the new shared library (`0.0.1`, like the other shared libraries' start).

Check after merging `main` that the API's image tag is still unused.

## Done when

- [ ] Bookings are stored, retries are safe, taken dayparts are refused and availability is public
      without personal data.
- [ ] `/reserveren` shows taken dayparts and still works when availability is unavailable.
- [ ] Terraform changes and deploy order are described in the pull request.
- [ ] READMEs, changelogs and versions are updated; AOT publish and CI pass.
- [ ] `PLAN.md` is deleted in the last commit.
