# Foundation access API

The .NET 10 Native AOT API behind the foundation website's access requests
(toegangsverzoeken): members ask for access to the clubhouse locks, and managers decide on
those requests. Any signed-in user can submit a request, which the API stores in Firestore. Members
of either Workspace group, `stichting@scpp.nl` or `bestuur@blokhutdewildert.nl`, can list and read
requests, approve or reject them, and withdraw decisions. Per request category managers set an
access policy ([Toegangsbeleid](#toegangsbeleid)), which can approve a new request by itself or
refuse it.

## Endpoints

All paths are lowercase with no `/api` segment. Everything this API serves sits below
`/access`, so later resources such as `/access/locks` join `/access/requests`. The gateway forwards `/access` to
this API (`https://api.blokhutdewildert.nl/access/requests`).

Every JSON response uses the shared envelope `{"data": …, "error": null, "trace": {"traceId": "…"}}`:
the DTOs named below are the `data` value, an error has `"data": null` and
`"error": {"status", "code", "message", "fields"?}`, and `trace.traceId` equals the `X-Trace-Id` header
(which CORS exposes to the frontend). See the [api-hosting README](../../shared/api-hosting/README.md)
for the contract and the tracing setup. `GET /` is plain text.

| Method and path | Who | Behaviour |
| --- | --- | --- |
| `GET /` | anyone | plain text `Access API` (deployment smoke check) |
| `POST /access/requests` | any signed-in user | creates a request (`SubmitAccessRequestDto`: `category`, `locks`, `start`, `end`, `reason`), pending or approved by the [access policy](#toegangsbeleid), and mails the board: `201` with `Location` and a `SubmittedAccessRequestDto`; `400` for an invalid body; `409` `period-reserved` when the period overlaps a time in which the clubhouse is rented and `503` when that could not be checked (nothing is stored, mailed or sent to Bold), see [Reservations](#reservations); `409` `bold-user-not-found` when Bold has no user with the requester's e-mail address (nothing is stored or mailed), see [Bold](#bold-smart-locks); `409` `category-blocked` when the policy blocks the category; `503` when the policy could not be read or the request could not be stored |
| `GET /access/blocked-periods?from=&to=` | any signed-in user | the times in which the clubhouse is rented and no access can be requested (`BlockedPeriodsDto`: `periods`, each with `start` and `end` as UTC instants), the ones that start first first, for the days `from` to `to` (`yyyy-MM-dd`, days in Amsterdam, both included); `400` keyed `from` and `to` for a date that is missing or not valid, for `to` before `from`, for more than 731 days from `from` to `to` or for a date before 2000-01-01 or after 2999-12-31; `503` when they could not be read, see [Reservations](#reservations) |
| `GET /access/requests?status=` | managers | the requests, optionally filtered by `pending`, `approved` or `rejected`, soonest `start` first; `400` for another status; `503` |
| `GET /access/requests/{id}` | managers | one request; `404` when unknown; `503` |
| `PUT /access/requests/{id}/decision` | managers | sets or replaces the decision (`AccessRequestDecisionDto`: `outcome`, `comment`, `notify`); idempotent; with `notify` the requester is emailed; needs `If-Match` with the `revision` the manager saw; `200` with the updated request; `400` for an invalid body; `403` for the manager's own request; `404`; `412` when the request changed since; `428` without `If-Match`; `409` if email processing cannot confirm the saved decision; `409` `bold-user-not-found` / `bold-user-ambiguous` / `bold-user-changed` / `period-not-supported` and `502` `bold-unavailable` (nothing saved) or `502` `lock-access-failed` (saved) for the smart locks, see [Bold](#bold-smart-locks); `503` |
| `DELETE /access/requests/{id}/decision` | managers | withdraws the decision, so the request is pending again; needs `If-Match` like `PUT`; `200` with the updated request (pending, with its new `revision`); `403` for the manager's own request; `404` when there is no request or no decision; `412` (also when another manager decided while the shares were brought in line); `428`; `503`; `502` `lock-access-failed` (see [Bold](#bold-smart-locks)) |
| `PUT /access/requests/{id}/lock-access` | managers | brings the access in Bold in line with the stored decision again, without a body: the retry after a failure; needs `If-Match` like the decision routes; `200` with the updated request; `403` for the manager's own request; `404`; `412`; `428`; `409` `bold-user-not-found` / `bold-user-ambiguous` / `bold-user-changed`; `502` `bold-unavailable` / `lock-access-failed`; `503` |
| `GET /access/policies` | managers | all six categories in a fixed order, each an `AccessPolicyDto`; `503` |
| `PUT /access/policies/{category}` | managers | replaces the rules of one category (`AccessPolicyRulesDto`); needs `If-Match` with the `revision` seen, `"unsaved"` for a category nobody has saved; `200` with the saved `AccessPolicyDto`; `400`; `404` for an unknown category; `412`; `428`; `503` |

### Submitting a request

```json
{ "category": "kamp",
  "locks": ["voordeur-grote-gebouw", "magazijn-buitendeur"],
  "start": "2026-12-28T16:00:00Z", "end": "2026-12-28T22:00:00Z",
  "reason": "Winterkamp welpen: opbouw." }
```

`locks` are lock ids (see `AccessLockId`), `start` and `end` are timestamps **with an offset**
(a time without one is a `400`, because it would be read in the server's zone), and the reason
is 10 to 500 characters once trimmed. The requester is never part of the body: the API takes the
`email` (lowercased) and `name` claims of the bearer token, so a member cannot ask on behalf of
someone else, and a token without an `email` is `403`. Validation (all problems at once, keyed
`category`, `locks`, `start`, `end`, `reason`): at least one lock, each only once; `start` not more than five
minutes in the past (the form checks it when the button is pressed); `end` after `start` and at
most two years ahead.

`category` is required. Send one of `draaidag`, `afwijkende-draaidag`, `kamp`,
`ophalen-uitleen-materiaal`, `voorbereiden-opruimen-programma` or `overig`.
The API converts both instants to Europe/Amsterdam to check the calendar dates.
Draaidag requires a Saturday. Only Kamp can span multiple calendar days. A request can end
at midnight because access stops at the start of the next day. Kamp may start and end on the same day. The late-access notice in the form asks the member to explain
their request for the board's review. Late hours can be submitted.

Firestore stores the same category string. Request responses include `category` when
present. Older documents remain readable and updates preserve the original category,
including names introduced by a newer API.
Release the API and frontend together. The old form omits this mandatory field, and
the old API does not store it. After switching versions, members with an older form
still open must reload it before submitting.

The API sets `status`, `submittedAt` and a `history` with a `submitted` entry, and answers `201`
with `Location: /access/requests/{id}`. The status is `pending`, or `approved` when the
[access policy](#toegangsbeleid) approved it. The answer is a `SubmittedAccessRequestDto`: what the
member may know, so without the history, without the reserved periods and without who decided or
what they wrote. A manager can decide while the locks of an automatic approval are being shared, so
the status can be `rejected` too. A pending one looks like this:

```json
{ "id": "BBVjr4TU7Jtyj5c47tWd",
  "requester": { "email": "mila@scpp.nl", "name": "Mila Koster" },
  "category": "kamp",
  "locks": ["voordeur-grote-gebouw", "magazijn-buitendeur"],
  "start": "2026-12-28T16:00:00Z", "end": "2026-12-28T22:00:00Z",
  "reason": "Winterkamp welpen: opbouw.", "status": "pending",
  "submittedAt": "2026-12-03T18:10:00Z",
  "revision": "2026-12-03T18:10:00.000001Z" }
```

`name` is `null` when the session has none. `decision` is left out while the request is pending and
holds the latest decision otherwise: `outcome`, `at`, `notified` and, only when the policy approved
it, `automatic`. The managers' routes answer an `AccessRequestDto`, whose `decision` also has `by`
and `comment`, and which has the `history`.
`revision` is the version of the request the answer shows (Firestore's `updateTime`): opaque, to be
compared and sent back, never parsed. Every answer that carries a request carries its current `revision`.

### Reservations

While the clubhouse is rented, nobody else is on the premises, so a member cannot ask for access then, **to any lock**,
whatever the reservation rents. The booking API holds each daypart of an approved or completed reservation as a slot
document in the collection `booking-slots`, which holds no personal data; this API reads only that collection, never the
reservations themselves, and never writes to it.

- **What is read.** The slot documents are a contract with the booking API, documented in
  [its README](../booking-api/README.md#slot-document-booking-slotsyyyy-mm-dd-daypart): the id is `{yyyy-MM-dd}-{daypart}`
  and the fields are `bookingId`, `date`, `daypart` (`ochtend`, `middag` or `avond`), `start` and `end` (timestamps) and
  `expiresAt`. Only `start`, `end`, `expiresAt` and `bookingId` are used; `bookingId` goes only to managers (see "Warnings on a request"). One `runQuery` with a range on the document id (which starts
  with the date, needs no index and selects a document whatever fields it has or lacks) reads the days around the period (the
  period plus an hour on each side, widened by a day each way, so the hour of margin at midnight is caught), and the slots
  are then cut to the ones that really share time with it. A slot past its `expiresAt` counts as gone before Firestore deletes it. The service account already
  has `roles/datastore.user` on the database, so this needs no infra change.
- **A slot of another shape** (an unknown daypart, a date or daypart that disagrees with its id, a missing or mistyped field,
  a start and end that are not the hours of that daypart on that day in Amsterdam: ochtend 08:00–12:00, middag 12:00–17:00,
  avond 17:00–22:00) is not skipped, because a skipped slot would let a request through for a rented time:
  it is a `503` with the failure category `invalid-response`, like a document of access requests.

- **A blocked period** is the time of a held daypart from an hour before it starts to an hour after it ends. Windows that
  overlap or touch are merged into one period: ochtend and middag of one renter, or two renters back to back, are
  07:00–18:00 together, and ochtend with avond are 07:00–13:00 and 16:00–23:00. The calculation is in instants, so an hour
  is an hour of real time on the days the clocks change.
- **An overlap** is `request.start < period.end && period.start < request.end`: a request that ends exactly where a blocked
  period starts, or starts where it ends, is allowed.
- **Refusing.** `POST /access/requests` checks the period after validation and before Bold is asked: `409` `period-reserved`
  when it overlaps a blocked period. The answer holds no periods (they are at `GET /access/blocked-periods`) and nothing
  about who rents. Nothing is stored, the board is not mailed and Bold is not called.
- **Checked again when the request is stored.** A reservation can be approved while Bold is being asked. So the request is
  created in a Firestore transaction that reads the slots of its period again: a slot held in that time since makes the
  answer `409` `period-reserved` and nothing is stored or mailed, and Firestore does not apply the commit when a slot appears
  between that read and the commit. A commit that Firestore aborts is tried again in a new transaction, up to three times,
  after which the answer is `503`. The transaction is rolled back when it is not committed.
- **It fails closed.** When the slots cannot be read, or one has an unexpected shape, the answer is `503` and nothing is
  stored: a request is only stored when it is known to be free.
- **No override.** A manager cannot let a member through; deciding on a request that is already stored
  (`PUT` and `DELETE` on `.../decision`, `PUT .../lock-access`) never looks at the reservations.
- **Listing.** `GET /access/blocked-periods` gives every signed-in member the merged periods that overlap the days asked for,
  whole (a period that starts before the range or ends after it is not cut), as start and end only: never a booking id,
  building or renter. The range is at most 731 days (two years and one day, the furthest end a request may have), and its dates lie from
  2000-01-01 to 2999-12-31.
- **Warnings on a request.** The answers with an `AccessRequestDto` that is pending or approved and has not ended carry
  `reservedPeriods`: the blocked periods that overlap it, for the managers: `start`, `end` and `bookingIds`, the booking API's ids
  of the reservations whose dayparts make up the period (each once, in the order of the dayparts), so the rental team can open
  them at `/beheer/reserveringen`. Nothing else about the reservations: never the renter, building or what is rented. The ids
  stay out of `GET /access/blocked-periods`, which every member can read (a test pins its fields). Nothing is changed
  or refused: the request stays as it is and the board decides. The slots are read once per answer, for all requests in it,
  and each request then works out its own periods from the dayparts that reach into it, so a request shows the same periods in
  a list as on its own. A period whose last hour of margin has passed is no warning any more (a running request is not warned
  about a rental that is over). It is left out when there is none.
- **It fails closed.** When the slots cannot be read, the answer is still `200` and each request that would have been
  checked carries `reservedPeriodsUnavailable: true` instead, so a failed check never looks like "no warnings". The flag is
  on each request because the list is a bare array in the envelope.
- **What the booking API reads from here.** The booking API reads the collection `access-requests` with a field mask and uses
  only `status`, `start` and `end` to warn on reservations that overlap pending or approved access. These three fields are a
  contract: renaming or retyping them needs the booking API changed too (a test here pins them).
- **Logging** holds a failure category and a count, never a period together with a requester.

## Toegangsbeleid

The access policy says, per category, what happens to a new request. It applies when a request is
submitted: changing a policy never touches requests that are already stored, and it limits no
manager's decision. Members cannot read it.

| `mode` | A new request in the category |
| --- | --- |
| `review` | is pending, and a manager decides (the default) |
| `block` | is refused with `409` `category-blocked`; nothing is stored or mailed and Bold is not called |
| `auto` | is approved when every rule below holds, and is otherwise pending |

```json
{ "category": "overig",
  "mode": "auto",
  "groups": ["leiding@scpp.nl"],
  "monthlyLimit": 2,
  "days": [0, 1, 2, 3, 4, 5, 6],
  "start": 540, "end": 1020, "maximumDuration": 240,
  "locks": ["voordeur-grote-gebouw", "voordeur-kleine-gebouw"],
  "allowOvernight": false,
  "revision": "2026-12-22T10:00:00.123456Z",
  "updatedAt": "2026-12-22T10:00:00Z",
  "updatedBy": { "email": "karin@scpp.nl", "name": "Karin Willems" } }
```

The `PUT` body holds the same fields without `category`, `revision`, `updatedAt` and `updatedBy`,
and every one of them must be sent (`monthlyLimit` may be `null`). A category nobody has saved has
`revision` `unsaved`, no `updatedAt` and `updatedBy`, and the default rules: `review`, no groups,
and the times, days and limits the API holds in `AccessPolicyDefaults`.

### The rules

Times and durations are minutes and days run from Monday (`0`) to Sunday (`6`), all on the clock
and calendar in Europe/Amsterdam. An end at 00:00 counts as 24:00 of the day before. A camp over a
change of the clocks lasts what the calendar shows.

- **`groups`**: the requester is a member of at least one of these security groups, directly or
  through nested groups.
- **`monthlyLimit`**: the requester has fewer approved requests than this in the category, counting
  those that start in the same calendar month as the new one. Approvals by managers and by the
  policy both count.
- **`days`**: every day the request covers is one of these.
- **`start`** and **`end`**: the request starts no earlier and ends no later. For a camp these are
  the earliest arrival and the latest departure, so `end` may be before `start`.
- **08:00 to 22:00**: arrival and departure lie within it, whatever the rule says.
- **`maximumDuration`**: the request lasts no longer.
- **`allowOvernight`**: a camp that ends on a later day needs it.
- **`locks`**: every requested lock is one of these.

Saving checks ranges and steps (`400` with a field key): `start` 08:00 to 21:45 and `end` 08:15 to
22:00 in steps of 15 minutes; `maximumDuration` in half hours up to 14 hours, for `kamp` in hours up
to 96; `draaidag` has exactly `days` `[5]`; `monthlyLimit` `null` or 1 to 999; at most 10 different
group addresses, stored trimmed and in lowercase. An unfinished rule (no groups, days or locks, no
limit, or an end before the start) is saved, and approves nothing.

The evaluator (`Policies/AccessPolicyEvaluator.cs`) and the policy page's trial request follow the
same rules. Both are tested against [`tests/policy-cases.json`](tests/policy-cases.json); change the
rules in both places and add a case there.

### Groups

Only groups with Google's Security label count: anyone who may add members to an ordinary mailing
list could otherwise give someone access. The API asks the Cloud Identity API with its own service
account, through the shared [Google groups library](../../shared/google-groups/README.md). The
account needs the Workspace admin role Groups Reader; see
[Roll out the access policy](../../../infra/README.md#roll-out-the-access-policy).

A `PUT` with mode `auto` checks its groups first. The `400` then lists the unusable addresses under
`groups-unknown` (no such group), `groups-not-security` (no Security label) or `groups-unreadable`
(the API may not read it), and `503` means Google could not be asked. The other modes are not
checked, so a category can be blocked while Google is down.

### Any doubt goes to the board

Only `block` refuses. Everything else that stops an automatic approval gives a normal pending
request: an unfinished rule, a request outside the rules, somebody outside the groups, Google
failing or not answering within 5 seconds (one warning in the log), Bold not giving exactly one
user, a policy saved while the request was being checked, or a period that has ended by the time the
request is stored (the form accepts a start of a few minutes ago). The log holds the category, the mode
and reason codes, never groups, addresses or names. Only a policy that cannot be read at all is a
`503`, with nothing stored.

The rules that need no outside data are checked first, and only then is Google asked, at the same
time as Bold. The request is stored in the Firestore transaction that also reads the slots: for an
automatic approval it reads the policy again, which must have the same revision, and counts the
month's approvals. So two requests submitted at once cannot both take the last place, and a request
over the limit is stored as pending in that same commit.

### What an approval does

The request is created as approved, with the Bold user. Its `decision` and history entry carry
`automatic: true`, an empty comment and as `by` the fixed actor `Toegangsbeleid` with the sender's
address; `automatic` is left out everywhere else. The member who submitted is told neither `by` nor
the comment. Then the locks are shared and the answer holds the
request as it is by then, so `lockAccess` shows `granted` or `failed`. A failed share is still
`201`. A manager can revise or withdraw the decision like any other.

The requester gets the usual approval mail, with `Automatisch goedgekeurd volgens het
toegangsbeleid.` where a manager's name would be, once every lock is shared. When the period ends
while that is being done, there is no access to announce and nothing to try again: nobody is mailed,
and the log says so. The board is told
that the request was approved and needs no action, at most once per member per hour, counted apart
from the mail about pending requests. When the locks failed, the board is instead always mailed that
they need another try on the request page (`PUT .../lock-access`), and the requester is not mailed.
The retry mails nobody either: the board tells the requester, or approves again with `notify`.
When a manager decides while the locks are being shared, neither mail about the approval is sent.

### Policy storage

One document per category in the collection `access-policies`, with the category's name as its id,
the fields of the response (`days` as strings, no `monthlyLimit` when there is none) and no
`expiresAt`. The revision is Firestore's `updateTime`, and a write carries it as a precondition. A
document of another shape is a `503` (`invalid-response`), not guessed at. The counting query is one
equality on `requester.email`, so there is no index or IAM change for Firestore.

**Rolling back** to a version without policies ignores them: every request is pending again.
Requests approved by the policy still read, but a manager's change made with the old version drops
their `automatic` mark from the history.

### Managing requests

Managers are the holders of the permission `Access:ManagePermission`; see
[Authentication and authorization](#authentication-and-authorization). A member without it gets
`403` on every route but `POST /access/requests` and `GET /access/blocked-periods`.

- **The list** is sorted by `start` (soonest first), then `submittedAt`, then `id`. The status is
  matched exactly (`pending`, `approved`, `rejected`); a missing value, another case or any other
  text is a `400` keyed `status`. The list is not paged: it holds the requests of a small
  association, and each is deleted three months after its period ended.
- **Ids** are the 20 letters and digits the API generates. Any other id is a `404` without
  calling Firestore. A request whose `expiresAt` has passed is `404` even if Firestore's TTL has
  not deleted the document yet (it can take up to a day).
- **A decision** (`PUT .../decision`) sets `status` to the `outcome` and stores `decision`
  (`outcome`, `by`, `at`, `comment`, `notified`). `by` is the signed-in manager, from their token;
  nothing about who decided, when, or the status is read from the body. The `comment` is trimmed
  and at most 1000 characters (`400` keyed `comment`).
- **A revision**: deciding on a request that already has a decision replaces it and records
  `revised: true` in the history entry. The earlier entries stay. Deciding again with the same
  outcome and comment changes nothing and writes nothing (so `PUT` can be repeated safely), also
  when another manager repeats it.
- **A withdrawal** (`DELETE .../decision`) makes the request `pending` again, removes `decision` and
  appends a `withdrawn` entry. Deciding afterwards is not a revision, because there is no decision.
- **Not your own request.** A manager cannot decide on, or withdraw the decision on, a request
  they made themselves: `403`, nothing is written. The token's e-mail address is compared with the
  requester's (both lowercase). Another manager has to decide.
- **Two managers at once.** `PUT` and `DELETE` on `.../decision` name the `revision` the manager saw
  in `If-Match`, as one quoted strong entity tag (`If-Match: "2026-12-06T10:00:00.123456Z"`). Without
  a usable one (missing, weak `W/"…"`, a list or `*`) the answer is `428` `precondition-required`
  and Firestore is not asked. When the stored request is at another version the answer is `412`
  `precondition-failed` and nothing is written: a stale screen cannot approve a request a colleague
  rejected meanwhile, and an old Undo cannot withdraw a colleague's later decision. The write itself
  carries the same version as Firestore's `updateTime` precondition, so a change that slips in
  between the read and the write is a `412` too. The API never retries on a newer state; the manager
  has to look at what changed first. A successful `PUT` or `DELETE` answers with the request and its
  new `revision`, which is the one to use for an Undo.
- **`notify`** mails the requester the decision once it is stored (see [E-mail](#e-mail)).
  `notified` is `true` on the decision and on its history entry when Gmail accepted the mail, and
  `false` otherwise, also for a decision nobody asked a mail for.

### Storage

Each request is a document in the `access-requests` collection of the project's one Firestore
database (the document id is the request id), written with the Firestore REST API and the Cloud
Run service account's token from the metadata server (scope `datastore`). The settings, the named HTTP clients and
the token source are those of the shared [Firestore library](../../shared/firestore/README.md) (`AddFirestore("Access:Firestore")`). The document has the
fields of the response, with timestamps as Firestore timestamps, and `expiresAt`: three months
after `end`. A decision changes only `status`, `decision`, `lockAccess` and `history`: the update names those
fields in its update mask (a pending request has no `decision`, which removes the field) and
carries the precondition above, and Firestore's answer gives the new `revision`. Reads are a document `GET` and a `runQuery` with at most one
equality filter, on `status` for the list or on `requester.email` for the month limit, which needs
no composite index. A document that does not have the
shape this API writes is a `503` (`invalid-response`), not guessed at. Firestore's TTL policy (`infra/production/firestore.tf`) deletes the document
shortly after that. A clash of random ids is retried with a fresh id (three attempts); any other
failure is a `503` and is logged by category only. Nothing personal (e-mail, name, reason, token)
is logged.

### Errors

A missing, invalid or expired token is `401` with `WWW-Authenticate: Bearer`; a valid token
without the manager permission is `403`. Unsupported methods on a route are `405`. An
anonymous request to an unknown path is also `401`, because the fallback policy requires a
signed-in user. Every one of these is an envelope with the codes `unauthorized`, `forbidden`,
`method-not-allowed` and `not-found` (a `401` keeps its `WWW-Authenticate` header), and an unexpected
failure is a `500` `internal-error` without details. The contracts
(`Scpp.Foundation.Access.Contracts`) use strict string enums (integers are rejected) and
follow the frontend's `lock-access-request.ts` and `access-request.ts`. A request's history
records `submitted`, `approved`, `rejected` and `withdrawn` events, so undoing a decision in
the frontend is a `PUT` of the previous decision or a `DELETE`, each with the `revision` the
decision it undoes returned.

## E-mail

Mail goes out through the Gmail API as `noreply@blokhutdewildert.nl`, shown as "Blokhut De Wildert" (the name is fixed in
the code), using the shared
[`Scpp.Shared.Gmail`](../../shared/gmail/README.md) library (the booking and contact APIs use it too).
The texts are plain Dutch text, with dates in `Europe/Amsterdam`.

- **The decision** (`PUT .../decision` with `notify: true`). The API claims the notification in
  Firestore after the decision is stored. The requester receives the email with
  `bestuur@blokhutdewildert.nl` as Reply-To. The subject says approved or rejected, or that the decision
  was changed. The body names the locks, the period, the reason, who decided and the comment, if any.
  - One mail per decision revision, including when a manager decides a series. A concurrent
    save of the same revision sees the existing claim.
  - Gmail acceptance sets `notified` on the original history entry and on the current decision
    if it is still that revision. If another manager revised or withdrew it during delivery,
    the first save returns `409` so the manager can reload the current request.
  - A confirmed failure leaves the decision standing with `notified: false`. Repeating the
    `PUT` with `notify: true` then retries the mail. When delivery is uncertain, the claim
    stays in place to prevent a duplicate.
  - A withdrawal (`DELETE`) never mails.
  - A requester address that is not a plain mailbox is not mailed (category `invalid-recipient`).
- **An automatic approval** mails the requester and the board, see [What an approval does](#what-an-approval-does).
- **A new request** (`POST /access/requests`) that is pending. The board (`AccessEmail:BoardTo`) can be mailed
  once per signed-in member per UTC hour, with Reply-To the requester and a link to that request on the
  manager page (`AccessEmail:ManageUrl` and the request id: `…/beheer/toegangsaanvragen/{id}`). Firestore coordinates the limit across API instances and expires
  the claims. All valid requests are stored and return `201` regardless of e-mail delivery.

Each mail is one attempt within 15 seconds, with no retry of its own. Logs hold the request id, the
kind (`decision`, `submitted`, `approved-automatically` or `lock-access-failed`) and Gmail's message id or a failure category (`gmail-rejected`,
`oauth-rejected` (or `oauth-rejected-invalid-grant`, `oauth-rejected-invalid-client`), `timeout`, `network`, `invalid-recipient`, …): never addresses, names, reasons or comments.

### The mailbox and its credential

`noreply@blokhutdewildert.nl` is a Workspace user. Its credential is an OAuth refresh token with only the
`gmail.send` scope, made once by signing in as that user with a Desktop OAuth client, and stored as
JSON `{"client_id", "client_secret", "refresh_token"}` in the Secret Manager secret
`access-gmail-oauth` (Terraform owns the secret container, an operator adds the version). Cloud Run
passes it as `ACCESS_GMAIL_OAUTH_JSON`. To rotate it, sign in again, add a new secret version and
deploy a new revision. If the OAuth client's consent screen is in testing, the token expires after
seven days: publish it to production (internal, for a Workspace-only user).

Check after deployment that the posting settings for `bestuur@blokhutdewildert.nl` accept mail
from `noreply@blokhutdewildert.nl` and replies from requesters. Gmail can accept a send that the group
later bounces, so verify delivery to the group.
`blokhutdewildert.nl` has no DMARC record yet; adding one makes the mail more likely to be accepted
by other providers.

## Bold smart locks

The doors are Bold smart locks. A manager's decision decides who may open them: the API makes Bold match the
stored decision, with Bold's own API and shares.

- **Only shares.** The API searches users (`GET /v2/users`) and creates, lists and deletes shares
  (`/v2/shares`). It never creates Bold users or invitations, and a test fails if any call to Bold tries.
- **The requester** is the user of organization `Bold__OrganizationId` whose e-mail address equals the
  requester's (ignoring case; Bold's search is a wildcard, so the matches are filtered). Nobody found is
  `409` `bold-user-not-found`; several are `409` `bold-user-ambiguous`. Nothing is saved then, and nothing is
  written to Bold.
- **At submit** (`POST /access/requests`) the same lookup runs, read-only and for the signed-in user's own address from the
  token, after the body is validated and before anything is stored, so the form can tell a member without a Bold account
  straight away: nobody found is `409` `bold-user-not-found`, nothing is stored and the board is not mailed. Bold being
  unreachable (or refusing the key, or answering with something unusable, such as a list with a `null` entry), or
  answering with several users (an e-mail address is a Bold login, so that should not
  happen), does **not** stop the request: it is stored and mailed as usual (and still `503` if it cannot be stored), and the
  check at approval has the last word. Nothing is written to Bold at submit.
- **Approved** gives one share per requested lock for exactly `start` to `end`: one unbroken window in Dutch
  local time (`Europe/Amsterdam`), only via the Bold app (administrate, remote activation, key fobs and PIN
  codes are all off), and Bold tells the member (`sendNotifications`). Each share also gets `autoRemoveAfter: "WEEK"`. Bold requires the receiver's own settings
  as well; they are sent as `personalSettings.notifications = false`. Nothing goes into Bold before a manager
  approves.
- **A changed Bold account.** When the e-mail address now belongs to another Bold user than the one the
  request's shares were made for, approving is refused (`409` `bold-user-changed`, nothing saved) until every
  lock of the request is recorded as removed, which a rejection or withdrawal does for the old user. Approving
  again then binds the new user.
- **The repeated hour.** Bold takes local dates and times without an offset, so a start or end in the hour that
  occurs twice when summer time ends (02:00 to 03:00 local, for example on 31 October 2027) cannot be sent. The
  request is refused on submit (`400` on `start` or `end`), and a stored request like that cannot be approved
  (`409` `period-not-supported`, nothing saved) but can be rejected. Periods that only span the hour are fine.
- **Anything else** (rejected, withdrawn, or an approved request whose period has ended) removes the shares.
  Every share is created with `autoRemoveAfter: "WEEK"`, so Bold deletes it by itself about a week after it has
  ended. The API runs no scheduled clean-up, but when a manager calls `PUT /access/requests/{id}/lock-access` after the
  period has ended, `LockAccessSynchronizer` deletes any shares it still owns straight away, including ones made before
  version 1.1.4 (which have no auto-removal), so a share can disappear before the week is up. Shares made before 1.1.4
  keep their auto-removal settings unchanged.
- **Ownership.** Every share carries `externalId = scpp-access:{requestId}:{n}:{lock}`. The API only ever
  deletes shares it recognises by that id (or whose id it stored), never a share somebody made in the Bold
  portal, and a lost answer to a create is recovered by adopting the share Bold reports as a duplicate.
  When a create may have succeeded without being heard of and Bold's list shows a share for that person and
  door without an `externalId`, the API cannot tell whether it is its own: it deletes nothing, keeps the lock
  `failed` (log category `unidentifiable-share`) and a manager checks that door in the Bold portal.
  The share recorded for a lock is recognised by its id too: when Bold's list leaves out external ids, repeating
  or revising an approval keeps the recorded share while it is still listed for that person and door (no
  duplicate conflict, no second share, no lock marked `failed`); one that is no longer listed is made again. If the
  answer to that new share is lost, the lock stays `failed` without the gone id, so a later removal does not take
  deleting the gone id for removing the share that may exist.
- **The order.** For an approval the Bold user is looked up first (nothing is saved if that fails: `502`
  `bold-unavailable`), then the decision is stored together with the Bold user, then the shares are made, and
  only when the access stands is the requester mailed. The Bold user is also stored (`lockAccess` with no locks yet)
  before the first share is made, also for an approval that was decided before Bold, so a withdrawal that
  arrives meanwhile finds it and removes what was made. A retry that finds nothing to change checks the
  revision once more, so an older retry never reports on a newer decision. When another manager decided while the
  shares were being brought in line, the answer is `412` and no mail is sent about either decision. If a share could not be set or removed after the
  decision was stored, the decision stays saved, each lock's result is stored in `lockAccess`
  (`granted`, `removed` or `failed`) and the answer is `502` `lock-access-failed`. `PUT .../lock-access`
  tries again. Two managers deciding at once end with Bold matching the last stored decision.
- **Time.** Cloud Run ends a request after 30 seconds, so the locks are brought in line in parallel within a
  shared budget of about 12 seconds, and the user lookup before a decision is saved has its own of about 6.
  A lock that runs out of time is recorded `failed` and the answer is `502` `lock-access-failed`; an
  unreachable Bold before the decision is saved is `502` `bold-unavailable`.
- **Logs** hold the request id, the lock, the Bold share id and a failure category: never the key or any header of a
  call to Bold. When Bold itself refuses a call, the log also holds its HTTP status (`BoldStatus`) and the `code` of its
  error body (`BoldErrorCode`, only when that is a plain identifier of at most 64 characters). That is how a refused
  share is told apart from an unreachable Bold.
- **Unsuccessful calls to Bold** (not 2xx, no answer, or a 2xx that cannot be used) log one line, `Bold call was not
  successful`, with the method and URL as sent (`BoldMethod`, `BoldUrl`), the request body (`BoldRequestJson`, `(none)` for
  a `GET` or `DELETE`) and what Bold answered (`BoldResponseJson`, `(no response)` when there was none). Both are cut on one
  line and at 4000 characters. The URL of a failed user lookup holds the requester's e-mail address, and Bold's error
  body can echo what it was sent. The body of a 2xx answer is never logged (user lists, a share's `webKey`), and a
  duplicate share or a share that is already gone is logged at Information, as it is recovered from.

## Authentication and authorization

The session cookie of the auth API is host-only, so this API never sees it. Callers send the
bearer token that `POST /auth/token` of the [auth API](../auth-api/README.md#tokens-for-other-apis)
hands out. The validation is done by the shared library
[`Scpp.Shared.Api.Authentication`](../../shared/api-authentication/README.md), which the booking API
uses too; the settings are `Access:Auth:Issuer`, `Access:Auth:Audience` and `Access:ManagePermission`, and
the host does not start when one is missing or invalid. The API validates the token offline with the keys of
`GET {Access:Auth:Issuer}/auth/jwks` (cached, refreshed at most hourly and, at most once a minute, for an unknown `kid`):

- algorithm `ES256` only, `typ` `at+jwt`, issuer `Access:Auth:Issuer`, audience
  `Access:Auth:Audience`, signature and lifetime (one minute of clock skew);
- the token must name a key (`kid`) that the auth API publishes; it is never tried against every
  key, and keys, `jwk` or `jku` headers inside the token are ignored;
- only the shape the auth API issues is accepted: exactly one audience, `sub`, `jti` and `iat`
  present, `iat` not in the future, and a lifetime (`exp` minus `iat`) of at most five minutes
  (the auth API's `TokenEndpoint.Lifetime`; change both together). Anything else is `401`, and
  only the reason category is logged;
- only keys that are P-256 signing keys for ES256 and have a `kid` are taken from the key set;
- claims are not remapped, so the policy reads `permissions` as sent by the auth API.

When the key set cannot be fetched nobody is signed in (`401`): the API fails closed.

Every route needs a signed-in user whose token has a non-empty `email` (otherwise `403`). The
management routes also require the permission `Access:ManagePermission` in the token, as one of the
token's `permissions` (an exact match). Which Google Workspace groups hold it is configured in the
auth API (`Auth:Permissions`, set in Terraform). Members of either `stichting@scpp.nl` or
`bestuur@blokhutdewildert.nl` qualify, directly or through nested groups. Add a group using the next
`Auth__Permissions__0__Groups__n` in `infra/production/apis.tf`. Group changes reach a user with their
next token (at most five minutes, and the auth API caches memberships for ten). A test walks the
routing table, so a route added later cannot be reachable without a policy. Tokens, emails and request bodies are never logged.

## Configuration

| Setting | Source | Meaning |
| --- | --- | --- |
| `Access__Auth__Issuer` | Cloud Run env | origin of the auth API (`https://auth.blokhutdewildert.nl`); the JWKS is read from `/auth/jwks` there |
| `Access__Auth__Audience` | Cloud Run env | the gateway's origin (`https://api.blokhutdewildert.nl`); must equal the auth API's `Auth:Tokens:Audience` |
| `Access__ManagePermission` | Cloud Run env | permission that allows management; default `access-requests.manage` |
| `Access__Firestore__ProjectId` | Cloud Run env | the Google Cloud project of the Firestore database; the host does not start without it |
| `Access__Firestore__EmulatorHost` | Development only | `host:port` of a local Firestore emulator; refused in any other environment |
| `AccessEmail__From` | Cloud Run env | the sender's address, a plain address without a name (`noreply@blokhutdewildert.nl`); the name is added by the API |
| `AccessEmail__ReplyTo` | Cloud Run env | Reply-To of the decision mail (`bestuur@blokhutdewildert.nl`) |
| `AccessEmail__BoardTo` | Cloud Run env | recipient of the board's mails (`bestuur@blokhutdewildert.nl`) |
| `AccessEmail__ManageUrl` | Cloud Run env | the manager page; the board mail links to one request below it, `{ManageUrl}/{id}` (`https://blokhutdewildert.nl/beheer/toegangsaanvragen`); `https` and no credentials, loopback only in Development |
| `ACCESS_GMAIL_OAUTH_JSON` | Secret Manager `access-gmail-oauth` | Gmail credential JSON (see [E-mail](#the-mailbox-and-its-credential)) |
| `Bold__OrganizationId` | Cloud Run env | the Bold organization the locks and users belong to (`142540`) |
| `Bold__Devices__<lock>` | Cloud Run env | the Bold device id of each lock, for all four: `FrontDoorLargeBuilding`, `FrontDoorSmallBuilding`, `WarehouseInnerDoor`, `WarehouseOuterDoor` |
| `ACCESS_BOLD_API_KEY_JSON` | Secret Manager `access-bold-api-key` | the Bold API key as JSON, `{"key_id": "...", "secret": "..."}` (see [infra](../../../infra/README.md#access-api-smart-locks-bold)) |
| `Cors__AllowedOrigins__0..n` | Cloud Run env | explicit origins, no `*` |

Origins must be `https`, without a path; loopback `http` is only allowed in Development. The
host does not start with missing or invalid settings. CORS allows `GET`, `POST`, `PUT` and
`DELETE` with the `Authorization`, `Content-Type` and `If-Match` headers and no credentials.

## Local development

Start the [auth API](../auth-api/README.md) on port 5082, then:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/foundation/access-api/src/Scpp.Foundation.Access.Api -- --urls http://localhost:5083
```

`appsettings.Development.json` points the issuer at `http://localhost:5082`, uses
`http://localhost:5083` as audience, allows `http://localhost:4200` and sends Firestore calls to
an emulator on `localhost:8085` (project `demo-scpp`). Start it first, for example with
`gcloud emulators firestore start --host-port=localhost:8085` (needs Java and the
`cloud-firestore-emulator` component). Run the published binary from its own folder: the content
root is the working directory, which is where `appsettings.Development.json` is read.

The host does not start without Bold settings either. `appsettings.Development.json` holds placeholder
organization and device ids; set `ACCESS_BOLD_API_KEY_JSON` to a dummy (`{"key_id":"x","secret":"x"}`) and
approving a request answers `502` `bold-unavailable` (Bold refuses the key), which is also how the page
looks when Bold is down. The ids are not the real ones, so even a real key should not reach the real locks from a
development machine.

There is no metadata server locally, so Google cannot be asked about groups: saving an `auto` policy
with groups answers `503`, and nothing is approved automatically.

The host does not start without a Gmail credential. Locally set `ACCESS_GMAIL_OAUTH_JSON` to a dummy
(`{"client_id":"x","client_secret":"x","refresh_token":"x"}`): mails then fail with `oauth-rejected`
in the log, and requests and decisions work as usual. The example addresses in
`appsettings.Development.json` are `example.org`.

```sh
npm run nx -- run access-api:test
npm run nx -- run access-api:docker
```

## Deployment

The image is `scppnl/access-api:<Version>` (the csproj version), built from the Native AOT
publish and deployed to Cloud Run by CI. The service, secret container and Firestore access
are Terraform's; see [infra/README.md](../../../infra/README.md#access-api-and-token-signing-keys)
for the rollout order. The auth API 0.0.5 must be deployed before tokens can be issued.

## Next

The list is unpaged; add paging if the number of requests ever outgrows that.
