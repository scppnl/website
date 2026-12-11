# Master plan: managing reservations on the foundation website

Status: agreed, 2026-12-11. This plan records everything decided in the interview about
reservations (verhuur) on `blokhutdewildert.nl`. Each pull request below gets its own subplan,
written from this document, before work on it starts. A subplan may settle the points this plan
leaves open (see [Open points per pull request](#open-points-per-pull-request)), but it does not
change a decision recorded here without asking first.

## Goal

1. **Store reservations.** Today `POST /bookings` mails the rental team and stores nothing.
2. **Manage them** on a page under `/beheer`, next to the access requests.
3. **Keep members out while the clubhouse is rented.** A member cannot request lock access
   (toegang aanvragen) for a period that overlaps an approved reservation.

## Where things stand

- **Booking API** (`src/foundation/booking-api`, version 1.0.4): a public `POST /bookings`,
  protected by Turnstile. It validates the booking, mails `verhuur@scpp.nl` from `noreply@scpp.nl`
  and logs one receipt. It stores nothing and has no authentication.
- **Access API** (`src/foundation/access-api`, version 1.0.10): access requests in the Firestore
  collection `access-requests`. Managers decide on them with `If-Match` revisions, and decisions
  are synced to Bold. Authentication is a bearer token from the auth API with the permission
  `access-requests.manage`.
- **Auth API** (`src/foundation/auth-api`, version 1.0.4): maps Workspace groups to permissions
  (`Auth__Permissions__n__*` in `infra/production/apis.tf`) and keeps the whitelist of return pages.
- **Frontend** (`src/apps/frontpage-foundation`, version 1.0.10): the booking form `/reserveren`,
  the access request form `/toegang-aanvragen` and the manager page `/beheer/toegangsaanvragen`.
- **Gateway** (`src/foundation/api-gateway`, version 1.0.1): already forwards `/bookings` and
  `/access`, and everything below them.
- **Infra** (`infra/production/firestore.tf`) is already partly prepared. The collection
  `booking-requests` has a TTL policy on `expiresAt`, and `booking-api` already has
  `roles/datastore.user` on the database. So does `access-api`, so it can read booking data
  without a new grant.
- **The booking itself** is one date, one or more dayparts and one rental option. The dayparts
  are ochtend 08:00–12:00, middag 12:00–17:00 and avond 17:00–22:00, in Europe/Amsterdam time.
  The rental options are `groot`, `klein`, `beide` and `terrein`.

The version numbers above are the baseline on 2026-12-11. Every pull request takes the next free
patch version when it merges (see `AGENTS.md`).

## Decisions

### Reservation statuses

| Status (UI) | Wire name | Meaning | Takes the slot? |
| --- | --- | --- | --- |
| Aangevraagd | `requested` | Submitted by a renter or added by a manager; not yet decided. | No |
| Goedgekeurd | `approved` | The board accepted the date; the agreement is sent. | **Yes** |
| Afgerond | `completed` | The renter signed the agreement and paid; set by a manager. | **Yes** |
| Afgewezen | `rejected` | The board declined it. | No |
| Geannuleerd | `cancelled` | Cancelled by the renter or the board, at any stage. | No |

Wire names are English, like the access API's (`pending`, `approved`, `rejected`). The UI is Dutch.

Allowed changes, all made by a manager:

- `requested` → `approved`, `rejected` or `cancelled`.
- `approved` → `completed` or `cancelled`.
- `completed` → `cancelled`.
- **Undo** is possible for every change. It returns the reservation to the status it had before,
  the same way decisions on access requests can be withdrawn. Undoing into `approved` or
  `completed` takes the slot again and is refused when another reservation holds it meanwhile.
- `afgerond` is not set automatically when the date passes. Signing and paying are not tracked
  separately: `afgerond` means both have happened.

### One renter at a time

- Only one renter can be on the premises at any moment. Two reservations clash when they share a
  date and a daypart, **whatever building or terrein each one rents**.
- **No double bookings.** Only `approved` and `completed` reservations hold their dayparts, so
  approving (or undoing into a holding status, or editing a holding reservation) is refused when
  another reservation holds one of those dayparts.
- `requested` reservations do not hold anything. Several requests for the same slot can exist
  side by side; a manager can approve only one of them.
- **Back to back is allowed.** One renter can have the ochtend and another the middag of the same
  day. There is no buffer between renters.

### Availability on `/reserveren`

- The booking form shows which dayparts are no longer available: those held by an `approved` or
  `completed` reservation.
- The booking API refuses a new booking for a daypart that is held (`409`), so a stale page
  cannot book it.
- The public answer says only which date and daypart are taken: nothing about the renter or the
  building.

### Blocking access requests

- A member cannot submit an access request (`POST /access/requests`) whose period overlaps a
  **blocked period**. That covers **all locks**, whatever the reservation rents.
- A blocked period is the time an `approved` or `completed` reservation holds, **plus one hour
  before and one hour after**. Neighbouring dayparts of one reservation join up: ochtend + middag
  is blocked 07:00–18:00, ochtend + avond is blocked 07:00–13:00 and 16:00–23:00. Overlapping
  windows of back-to-back renters merge in what the member sees.
- **No override.** A manager cannot let a member submit through the regular flow anyway; that is
  out of scope.
- The access request form shows the blocked periods before the member picks a period. It shows
  times only, never who rents or what. Any signed-in member may see them.
- The opposite direction does not exist: an approved access request does **not** block a
  reservation.

### Existing requests that conflict

When a reservation becomes `approved` or `completed` while an access request for an overlapping
period is already `pending` or `approved`, nothing changes automatically. Nothing is rejected and
no Bold share is removed. Instead:

- `/beheer/toegangsaanvragen` shows a **warning** on that access request.
- The reservation management page shows a **warning** on that reservation.

Managers may still approve a conflicting pending access request; the warning is all they get.

### Management

- **Who.** A new permission, `bookings.manage`, held today by the same groups as
  `access-requests.manage` (`stichting@scpp.nl` and `bestuur@blokhutdewildert.nl`). It is a
  separate permission so a rental team can be split off later with only a configuration change
  in `infra/production/apis.tf`.
- **Page.** `/beheer/reserveringen`: a list like `/beheer/toegangsaanvragen`, filtered by status
  and sorted by date (soonest first). No calendar for now. The admin navigation gets a link to it.
- **Manager actions:**
  - Change the status (see above), with an optional comment and an optional mail to the renter.
  - Undo a status change.
  - Edit the details: date, dayparts, rental option, number of guests, name, organisation,
    e-mail address, phone number and remarks.
  - Add a reservation by hand, for bookings that come in by phone or mail.
  - No internal notes.
- **Two managers at once.** Every change names the revision the manager saw (`If-Match`), as in
  the access API: `428` without one, `412` when the reservation changed meanwhile.
- **The mail to the rental team** for a new booking stays, and gains a link to
  `/beheer/reserveringen`.

### Data

- Reservations are stored in the project's one Firestore database, in the collection
  `booking-requests` that `infra/production/firestore.tf` already lists (TTL on `expiresAt`).
- **Retention:** a reservation is deleted three months after its date. A reservation that is
  `rejected` or `cancelled` is deleted three months after that decision. Firestore's TTL does the
  deleting; the API sets `expiresAt`.
- **No import** of existing bookings. Managers add the upcoming ones by hand.
- **No sync** to an external calendar. The site is the only source.
- **Logging** follows `AGENTS.md`: no new log fields with contact or booking details, no request
  bodies. The existing booking receipt log keeps its current fields.

### Architecture

- **The booking API owns reservations.** It stores them, serves the public availability and the
  management routes, and gets bearer-token authentication like the access API (issuer
  `https://auth.blokhutdewildert.nl`, audience `https://api.blokhutdewildert.nl`, permission from
  configuration). The public `POST /bookings` stays anonymous and protected by Turnstile.
- **The access API reads booking data directly from Firestore**, in the same project, rather than
  calling the booking API. It needs only which periods are held, so the booking API keeps a
  second collection with no personal data in it (see *Slot documents* below), and the access API
  reads only that collection.
- **The servers work out the warnings, not the browser.** A future rental team without
  `access-requests.manage` must still see the warning on a reservation, so the frontend cannot
  compute it by listing access requests itself.
- **Paths** follow `AGENTS.md`: lowercase, resource-oriented, no `/api`. Everything stays below
  `/bookings` and `/access`, which the gateway already forwards.

#### Slot documents (proposed for pull request 1)

To make "no double bookings" hold under concurrent approvals, the booking API claims each held
daypart as its own document. The proposal is a collection `booking-slots`, with document id
`{yyyy-MM-dd}-{daypart}`, holding the booking id, the daypart's start and end instants, the
status and `expiresAt`. The booking update and the slot documents are written in one Firestore
commit, with the precondition that each new slot document does not exist yet. A clash then fails
the commit, and no query-then-write race exists. Releasing a reservation deletes its slot
documents in the same commit.

The slot documents are what the public availability endpoint and the access API read. They hold
no personal data. `booking-slots` must be added to `firestore_ttl_collections`.

The subplan of pull request 1 confirms this design or replaces it with one that gives the same
guarantee.

## Pull requests

There are four pull requests, in this order. Pull requests 2 and 3 depend only on 1 and can be
worked on side by side. Pull request 4 needs both 2 and 3. Each one can be released on its own
without breaking anything: after pull request 1 nothing can be approved yet, so nothing shows as
taken and nothing is blocked.

Every pull request bumps each project it touches to the next patch version and adds a dated
`CHANGELOG.md` heading (see `AGENTS.md`). It updates the READMEs of what it changes, and keeps
the routes, the frontend callers, the tests and the documentation on the same paths.

### 1. Store bookings and show availability

Projects: booking API, frontend, infra.

- **Store.** `POST /bookings` stores the booking as `requested` in `booking-requests`, after
  validation and Turnstile, with `submittedAt`, `history` and `expiresAt`.
- **Refuse taken slots.** `POST /bookings` refuses a booking for a held daypart with `409`, an
  error code for this case and the dayparts concerned.
- **Availability.** A new public route, for example `GET /bookings/availability?from=…&to=…`,
  returns only the taken date and daypart pairs in a range. It is anonymous, read-only,
  limited to a bounded range and never answers with personal data.
- **Slot documents and the commit with preconditions** (see *Architecture*), ready for pull
  request 2 to take slots on approval.
- **Frontend.** `/reserveren` fetches availability in the browser (the page is prerendered),
  shows taken dayparts as unavailable, keeps them unselectable, and handles the new `409`.
- **Infra.** Add `booking-slots` to `firestore_ttl_collections`, and any configuration the booking
  API needs for Firestore (for example `Booking__Firestore__ProjectId`).

### 2. Reservation management

Projects: booking API, auth API, frontend, infra (and a shared library, if the subplan extracts
one).

- **Authentication.** Bearer-token authentication on the booking API, as in the access API, and a
  fallback policy that requires a signed-in user on every route except `GET /`, `POST /bookings`
  and the availability route. A routing-table test proves that no management route lacks a
  policy.
- **Permission.** `bookings.manage`, configured as `Booking__ManagePermission` and granted in the
  auth API's configuration (`Auth__Permissions__1__*`) to `stichting@scpp.nl` and
  `bestuur@blokhutdewildert.nl`.
- **Routes**, all with `If-Match` on changes:
  - List with a status filter.
  - Read one reservation.
  - Change the status, which takes or releases slots in the same commit and can mail the renter.
  - Undo the last change.
  - Edit the details, which moves slots for a holding reservation and gives `409` when they are
    held by another.
  - Add a reservation by hand.
- **Mail to the renter** on a status change when the manager asks for it, from the booking
  mailbox, with Reply-To the rental team. The mail to the rental team links to
  `/beheer/reserveringen` (`BookingEmail__ManageUrl`).
- **Frontend.**
  - The page `/beheer/reserveringen`, with a list, details, status actions with undo, an edit
    form and a form to add a reservation.
  - A link in the admin navigation, and the `/beheer` landing that fits the permissions the
    user has.
  - `canManageBookings` next to `canManageAccessRequests`.
  - `/beheer/reserveringen` added to `RETURN_PATHS` and to the auth API's
    `AuthSettings.ReturnPages`.
- **Infra.** The booking API's auth settings, permission and manage URL in `apis.tf`, and the
  auth API's new permission rule.

### 3. Blocking in the access request flow

Projects: access API, frontend.

- **Refuse on submit.** `POST /access/requests` reads `booking-slots` and refuses a request whose
  period overlaps a blocked period (held dayparts plus one hour on each side) with `409` and a
  code such as `period-reserved`, naming the blocked periods concerned. Nothing is stored and
  nobody is mailed. If the slots cannot be read, the answer is `503`: the check fails closed.
- **List blocked periods.** A new route for any signed-in member, for example
  `GET /access/blocked-periods?from=…&to=…`, returns the merged blocked periods (start and end
  only).
- **Frontend.** `/toegang-aanvragen` shows the blocked periods before the member picks a period,
  and explains the `409` when the form is submitted for one anyway.
- **Decisions are not blocked.** `PUT .../decision` on an existing request is not refused for a
  conflict (see *Existing requests that conflict*).

### 4. Conflict warnings on both management pages

Projects: access API, booking API, frontend, and infra if a new collection is added.

- **On access requests.** Each `pending` or `approved` access request whose period overlaps a
  blocked period carries the conflict in its DTO (for example the overlapping blocked periods),
  computed by the access API from `booking-slots`. `/beheer/toegangsaanvragen` shows a warning on
  it, in the list and in the detail panel.
- **On reservations.** Each `approved` or `completed` reservation whose blocked period overlaps a
  `pending` or `approved` access request carries the conflict in its DTO, computed by the booking
  API. `/beheer/reserveringen` shows a warning. It must work for a manager without
  `access-requests.manage`, so it shows the overlapping period and status, not the requester's
  name or reason. A link to the access request is shown only to managers who can open it.
- **How the booking API learns about access requests** is for the subplan to decide. The
  preferred design mirrors `booking-slots`: the access API keeps a collection with no personal
  data (request id, start, end, status), and the booking API reads only that. This avoids
  coupling the booking API to the access request document.

## Open points per pull request

For the subplans to settle; none of them changes the decisions above.

- **Pull request 1**
  - The answer to `POST /bookings` now that a booking is stored: keep `200` with an empty
    envelope for the current frontend, or `201` with `Location` and an id.
  - The order of storing and mailing the rental team, and what a mail failure answers. Until
    pull request 2 ships, the mail is the team's only notice of a booking. A retry after an
    uncertain failure must not create a duplicate booking without anyone noticing.
  - The exact shape of the availability route and the range it accepts.
  - Whether to move the access API's Firestore REST client (metadata token, documents, commit)
    into a shared library under `src/shared/`, or to copy what the booking API needs.
- **Pull request 2**
  - Whether to move the access API's JWT validation (`AccessAuthentication`,
    `JwksConfigurationRetriever`, token checks) into a shared library, or to copy it.
  - How a manager adds a reservation by hand: `POST /bookings` with a manager token and no
    Turnstile, or a separate route. Whether a reservation added by hand may start as `approved`.
  - Undo: a route of its own, or a status change back with the revision the earlier change
    returned (the access frontend's pattern).
  - Mail texts to the renter for each status.
- **Pull request 3**
  - The error code and the shape of the `409`, and the range the blocked-periods route accepts.
- **Pull request 4**
  - The collection of access periods, or another way for the booking API to see access requests.
  - The shape of the conflict in both DTOs.

## Out of scope

- A manager override for submitting an access request during a reservation.
- Approved access requests blocking reservations.
- A buffer between two renters.
- Calendar views and an export or sync to an external calendar.
- Importing existing bookings.
- Internal notes on reservations.
- Tracking signing and payment separately, or generating agreements and invoices.
- A confirmation mail to the renter when they submit a booking.
