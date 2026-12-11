# PLAN: reservation management

Pull request 2 of 4 for managing reservations. Branch `feature/bookings-management`, based on
`main`.

> **Remove this file before the pull request merges.** Plans do not go to `main`: delete
> `PLAN.md` in the last commit of this branch.

## The master plan

This plan works out pull request 2 of the master plan. The master plan is on the branch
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

- [2. Reservation management](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#2-reservation-management): the scope of this pull request.
- [Reservation statuses](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#reservation-statuses): the statuses, the allowed changes and undo.
- [One renter at a time](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#one-renter-at-a-time) and [Slot documents](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#slot-documents-proposed-for-pull-request-1).
- [Management](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#management), [Data](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#data) and [Architecture](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#architecture).
- [Open points per pull request](https://github.com/scppnl/website/blob/plan/master-reservations/docs/plans/reservations/master-plan.md#open-points-per-pull-request): this plan settles the points for pull request 2 below.

## Before you start

- **This needs pull request 1 (`feature/bookings-storage`) merged.** Merge the latest `main` into
  this branch first. Then read the booking API README's sections on storage and slot documents:
  they are the contract this work builds on.
- **Pull request 3 may be worked on at the same time.** It changes the access API and
  `/toegang-aanvragen`, not the booking API. Both pull requests bump the foundation site, so
  whichever merges second takes the next free version and resolves the changelog conflict.
- **Read `AGENTS.md`.** In short:
  - commit identity Michel Megens;
  - versions and changelogs for every project touched;
  - one .NET type per file;
  - no `/api` in paths;
  - logging rules: no new contact or booking fields in logs.

## Scope

Projects:

- `src/foundation/booking-api` (API and contracts)
- `src/foundation/auth-api`
- `src/apps/frontpage-foundation`
- a new shared library `src/shared/api-authentication`
- `infra/production`

Not in this pull request:

- the access API, which moves onto the shared authentication library in pull request 4;
- conflict warnings (pull request 4).

## Decisions this plan makes

These settle the master plan's open points for pull request 2. Check them in review.

1. **Shared authentication library.** Move the bearer-token validation into
   `src/shared/api-authentication` (`Scpp.Shared.Api.Authentication`). That covers:
   - `AccessAuthentication`, `JwksConfigurationRetriever` and `AccessTokenChecks` from the access API;
   - their settings, generalised to a configuration section the host names (`Booking:Auth:*`).

   The booking API uses the library. The access API keeps its own copy until pull request 4,
   because pull request 3 changes the access API at the same time.
2. **Adding by hand uses `POST /bookings` with a manager's bearer token.** It is the same
   resource, so the same route.
   - A request with a valid token that holds `bookings.manage` is a booking added by hand: no
     Turnstile, `source: manager`, and no mail to the rental team.
   - It may start as `requested` or `approved`. `approved` takes its slots, and the answer is
     `409` `slot-taken` when they are held.
   - A request with a token that does not hold the permission is `403`.
   - Without a token, the public rules of pull request 1 apply.
   - The date and the other validation rules are the same for both.
3. **Undo is a status change back.** It follows the access frontend's "Ongedaan maken" pattern:
   the frontend undoes a change with `PUT .../status` to the previous status, sending the
   `revision` that the change returned.
   - The API allows a backward move only to the `from` status of the latest history entry, and
     records it as an `undone` event.
   - Undoing into `approved` or `completed` takes the slots again: `409` `slot-taken` when another
     booking holds them meanwhile.
4. **The mail to the renter.**
   - It is sent only when the manager ticks *notify*, from `BookingEmail:From` with Reply-To
     `BookingEmail:To` (the rental team).
   - It is plain Dutch text that addresses the renter as *u*, with one text per new status:
     goedgekeurd (the agreement follows), afgewezen, geannuleerd and afgerond (thanks, all set).
   - An undo uses the text of the status it returns to, under a subject that says the reservation
     was changed.
   - There is one attempt per change. `notified` is stored on the history entry. Repeating the
     same `PUT` with *notify* retries a mail that failed, as `PUT .../decision` does in the
     access API.
5. **Editing replaces all details with `PUT /bookings/{id}`.** That means the renter fields and
   the rental fields; the status is not part of it.
6. **The token is opt-in in the frontend.** The management calls ask for a bearer token per
   request. Public booking calls never send one (see pull request 1's note on
   `accessTokenInterceptor`).

## Work

### Authentication and authorization (booking API)

- **Validation:** offline validation of tokens from the auth API, exactly as the access API does
  it. Read the access API README, *Authentication and authorization*.
- **Settings:** `Booking:Auth:Issuer`, `Booking:Auth:Audience` and `Booking:ManagePermission`.
- **Fallback policy:** a signed-in user with an `email` claim. Only `GET /`, `POST /bookings` and
  `GET /bookings/availability` allow anonymous callers.
- **The management routes** require `Booking:ManagePermission`. Add a test that walks the routing
  table, so no route can be reachable without a policy.
- **CORS:** `GET`, `POST` and `PUT`; the headers `Authorization`, `Content-Type` and `If-Match`;
  and expose `X-Trace-Id`.

### Routes (booking API)

All changes take `If-Match` with the `revision` the manager saw, as in the access API: `428`
without a usable one and `412` when the booking changed meanwhile. The precondition is part of
the Firestore write itself.

| Method and path | Behaviour |
| --- | --- |
| `GET /bookings?status=` | The list, optionally filtered by one status. Sorted by date, then first daypart, then `submittedAt`, then `id`. An unknown status is `400`. |
| `GET /bookings/{id}` | One booking; `404` when it is unknown, or when its `expiresAt` has passed. |
| `PUT /bookings/{id}/status` | `{ status, comment, notify }`. Follows the transitions and undo rule of the master plan. The same status and comment again changes nothing (idempotent). `409` `transition-not-allowed`; `409` `slot-taken` with the dayparts concerned. |
| `PUT /bookings/{id}` | Edits the details; it is validated like a new booking. A holding booking moves its slots, and the answer is `409` `slot-taken` when the new ones are held. |
| `POST /bookings` | Also adds a booking by hand (decision 2). |

### Slots and the commit (booking API)

- **One commit per change.** A change that takes, moves or releases slots writes, in one
  Firestore `:commit`:
  - the booking update, with the `updateTime` precondition;
  - every new slot, with `exists=false`;
  - every released slot, after checking that it still names this booking.

  A failed `exists` precondition on a slot becomes `409` `slot-taken`; a failed `updateTime`
  becomes `412`.
- **Retention:**
  - `rejected` and `cancelled` set `expiresAt` to three months after the change.
  - Undoing out of them restores three months after the date.
  - Slots take their booking's `expiresAt`.
- **History entries:** `submitted`, `added`, `status-changed` and `undone`, each with `at`, `by`
  (the manager's address), `from`, `to`, `comment` and `notified`. Edits add an `edited` entry
  that holds no field values.

### Contracts

- **`BookingDto`:** `id`, `status`, `source`, `renter`, the rental fields, `submittedAt`, the
  latest status change (`by`, `at`, `comment`, `notified`), `history` and `revision`.
- **Input DTOs:** status change, edit and add by hand.
- **Strict string enums,** as the access contracts have.

### Mail (booking API)

- **The mail to the renter:** see decision 4.
- **The mail to the rental team** links to the management page, with the new setting
  `BookingEmail:ManageUrl`.
- **Logs** hold the booking id, the kind of mail and Gmail's message id or a failure category:
  never addresses, names or comments.

### Auth API

- **Return pages:** add `/beheer/reserveringen` to `AuthSettings.ReturnPages`. The frontend's
  `RETURN_PATHS` gets the same entry; CI checks that both lists match.
- **The README** lists the new permission and the new return page.

### Frontend

- **Permissions:** in `auth/permissions.ts`, add `BOOKING_MANAGE_PERMISSION = 'bookings.manage'`
  and `canManageBookings`.
- **Navigation:**
  - The admin layout links *Toegangsaanvragen* and *Reserveringen*, each only for users with
    that permission.
  - `/beheer` sends the user to the first page they may manage, instead of always to
    `toegangsaanvragen`.
- **`/beheer/reserveringen`:**
  - A list with status filters (Aangevraagd, Goedgekeurd, Afgerond, Afgewezen, Geannuleerd) and
    a detail panel.
  - The status actions the current status allows, with a comment, *notify* and the
    *Ongedaan maken* banner. Follow the existing access request page, its fixes in #98 and #99,
    and its components (`list-navigation`, the status badge) wherever they fit.
  - An edit form.
  - *Reservering toevoegen*, to add a reservation by hand.
  - Clear messages for `409` `slot-taken`, `412` (reload and look again), `428` and `503`.
- **The service:** an HTTP service for the booking management calls against
  `BOOKING_API_BASE_URL` that opts in to the bearer token (decision 6).

### Infra (`infra/production/apis.tf`)

- **Booking API:**
  - `Booking__Auth__Issuer = "https://auth.blokhutdewildert.nl"`
  - `Booking__Auth__Audience = "https://api.blokhutdewildert.nl"`
  - `Booking__ManagePermission = "bookings.manage"`
  - `BookingEmail__ManageUrl = "https://blokhutdewildert.nl/beheer/reserveringen"`
- **Auth API:** `Auth__Permissions__1__Name = "bookings.manage"`, with `Groups__0 =
  "stichting@scpp.nl"` and `Groups__1 = "bestuur@blokhutdewildert.nl"`. Add a comment that a
  rental team can replace these groups later.
- **Deploy order:** the new settings are required at startup, so apply Terraform before the
  images are deployed. Describe the order in the pull request.

### Documentation

- **Booking API README:**
  - authentication;
  - the routes and errors;
  - statuses, transitions and undo;
  - slots and the commit;
  - mail;
  - retention.
- **The other READMEs:** the auth API README (permission and return page), `infra/README.md`,
  and a README and `CHANGELOG.md` for the new shared library.

## Tests and checks

- **Booking API: authentication.**
  - Every route's policy, by walking the routing table.
  - Missing, invalid and expired tokens, and a token without the permission.
  - The anonymous public routes.
- **Booking API: status changes.**
  - Every allowed and refused transition.
  - Undo, including undo into a holding status whose slot is gone.
  - Idempotent repeats.
  - `If-Match`: `428` and `412`.
- **Booking API: slots and the commit.**
  - Slot clashes on approve, edit and adding by hand.
  - Two approvals racing for one slot: exactly one wins.
  - Released slots that name another booking are left alone.
- **Booking API: mail and retention.**
  - The mail texts per status.
  - `notified` and retrying a failed mail.
  - Retention on reject, cancel and undo.
- **Shared library tests,** moved from the access API's authentication tests.
- **Frontend specs:**
  - navigation per permission and the `/beheer` landing;
  - list, filters, actions, undo, edit and adding by hand;
  - the error messages;
  - token opt-in, and that public calls never send a token;
  - `RETURN_PATHS`.
- **Native AOT:** publish and run the booking API with Native AOT and fix any new warnings.
- **CI:** run `npm run ci:projects` and `npm run ci`.

## Versions

Bump each touched project to its next free patch version when the pull request is ready, and add
a dated changelog heading:

- the booking API;
- the auth API;
- the foundation site;
- the new shared library (`0.0.1`).

After merging `main`, check that the image tags are still unused.

## Done when

- [ ] Managers can list, read, change the status of, undo, edit and add reservations, and double
      bookings are impossible, also when two managers act at once.
- [ ] Renters are mailed on request, and the rental team's mail links to the page.
- [ ] Only holders of `bookings.manage` reach the management routes and page.
- [ ] Terraform changes and deploy order are described in the pull request.
- [ ] READMEs, changelogs and versions are updated; AOT publish and CI pass.
- [ ] `PLAN.md` is deleted in the last commit.
