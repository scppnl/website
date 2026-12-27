# Foundation booking API

The .NET 10 Native AOT API accepts `POST /bookings`. It validates the booking fields and the Turnstile
verification, refuses a daypart that is already held, stores the booking in Firestore, emails the rental team,
logs one receipt and answers `201` with the booking's id. `GET /bookings/availability` tells anyone which dayparts
are held. Receipt logs retain the existing booking fields, including contact details and remarks; tokens and
secrets are excluded. See [Storage](#storage-and-availability).

## Cloudflare and GitHub setup

In the **De Wildert PenP** Cloudflare account, create a **Managed** Turnstile widget
named `scpp-booking-production`, with pre-clearance disabled. Allow these hostnames
(no scheme, port, or path):

- `scpp-foundation.de-wildert-penp.workers.dev`
- `blokhutdewildert.nl`

The foundation booking form uses action `booking`. Use a separate widget from
contact. If another hostname such as `www.blokhutdewildert.nl` serves the form,
explicitly add it to the widget, backend allowlist, and CORS configuration.

Keep the site key as a **repository secret** in GitHub **Settings → Secrets and variables →
Actions → Secrets**:

| Name | Value | Destination |
| --- | --- | --- |
| `BOOKING_TURNSTILE_SITE_KEY` | Widget site key | Foundation build; public in browser assets |

Existing contact site keys and the production
environment's `CLOUDFLARE_ACCOUNT_ID` variable and `CLOUDFLARE_API_TOKEN` secret
remain in use. The deployment token needs no Turnstile-management permission.

CI reads the booking site-key secret into the frontend build environment as
`BOOKING_TURNSTILE_SITE_KEY`. Production foundation builds require both contact
and booking site keys to be real, non-test keys. PR checks use dummy site keys and
mock verification. Association builds do not require the booking key. Nx includes
the booking site key in foundation build cache inputs.

The booking verification secret is already stored as
`booking-turnstile-secret-key:latest` in Google Secret Manager and attached to
Cloud Run as `BOOKING_TURNSTILE_SECRET_KEY`. No GitHub repository secret with
that name is needed. CI never reads it or passes it into frontend/image builds.

The main-only **production** environment also contains these non-secret variables:

- `GCP_WORKLOAD_IDENTITY_PROVIDER`: `projects/979979719406/locations/global/workloadIdentityPools/github/providers/scppnl-website`.
- `GCP_SERVICE_ACCOUNT`: `github-deployer@websites-514515.iam.gserviceaccount.com`.

These enable keyless Workload Identity Federation; no Google key secret is needed.

## API runtime and rollout

CI deploys each verified image digest to the existing `booking-api` Cloud Run
service in `websites-514515`, `europe-west4`, through the Artifact Registry
`dockerhub` mirror. Main pushes deploy selected APIs; manual main runs publish
and deploy both. PRs, other branches and runs with no selected APIs do not deploy.
Images use `scppnl/booking-api:<Version>` from the API `.csproj` for publication;
Cloud Run uses the verified digest, never a mutable tag or direct Docker Hub URL.

The production URL is `https://booking-api-979979719406.europe-west4.run.app`;
`GET /` must return HTTP 200 with exactly `Booking API`. Submissions use
`POST /bookings`. CI smoke-checks the root after deployment and records service,
revision, digest, commit and outcomes in the run summary. A deploy or smoke
failure fails the run; other successful API deployments stay live.

Verified partial publication successes still deploy while the publication job
and overall workflow remain failed. Before repeating publication, bump the
`.csproj` version of every selected tag already pushed, including unverified
pushes. See [publication recovery](../../../README.md#publish-api-images-to-docker-hub)
and [Cloud Run recovery and rollback](../../../README.md#cloud-run-api-deployments)
for deployment retries and moving traffic to a retained earlier revision. Follow
a rollback with a Git fix and a fresh image version before deploying again.

Cloud Run already attaches `BOOKING_TURNSTILE_SECRET_KEY` from Secret Manager
and stores the following non-secret settings. Runtime configuration is managed
in Google Cloud; image-only deployment preserves these values, secret attachments,
service account, scaling and ingress.

```text
Turnstile__AllowedHostnames__0=scpp-foundation.de-wildert-penp.workers.dev
Turnstile__AllowedHostnames__1=blokhutdewildert.nl
Cors__AllowedOrigins__0=https://scpp-foundation.de-wildert-penp.workers.dev
Cors__AllowedOrigins__1=https://blokhutdewildert.nl
```

`Booking__Firestore__ProjectId` is the project whose Firestore database stores the bookings
(`infra/production/apis.tf` sets it). The API does not start without it, so **apply Terraform before the
image that needs it is deployed**: add the setting and the `booking-slots` TTL field first, then merge.
See the [infra guide](../../../infra/README.md#firestore).

The management routes need the auth API's tokens, so the API also reads `Booking__Auth__Issuer` and
`Booking__Auth__Audience` (the auth API's origin and this API's origin, as bare HTTPS origins), `Booking__ManagePermission`
(`bookings.manage`) and `BookingEmail__ManageUrl` (the HTTPS URL of the management page, which the mail to the rental team
links to one reservation below). Terraform sets them, and the auth API must grant the permission. Without them the API does not start: **apply
Terraform before the image that needs them is deployed**. See [Managing reservations](#managing-reservations).

Settings are required at startup in every environment. Outside Development,
official test secrets and loopback hostnames are rejected. Allow outbound HTTPS to
`challenges.cloudflare.com:443`; serve the API over HTTPS. Optional `remoteip` is
omitted until the API host's proxy trust model is configured.

Deploy and verify the email-enabled API first. Then set repository variable
`BOOKING_API_BASE_URL` to its HTTPS origin, without `/bookings`, and rebuild/deploy
the frontend. Once `api.blokhutdewildert.nl` is live, use `https://api.blokhutdewildert.nl`:
the [API gateway](../api-gateway/README.md) Worker forwards `/bookings` to this service. An absent API URL or booking site
key disables submission with an unavailable notice; the calculator stays usable.
The frontend API URL setting is separate from Cloud Run deployment.

Changing GitHub secrets does not trigger a build. Run **Actions → CI → Run
workflow → main** with **sites_only** enabled after setting frontend keys or the
booking URL. This rebuilds/deploys the websites without publishing API images.

## Request and verification behavior

Keep the existing booking JSON fields and append `turnstileToken`, a nonblank
string of at most 2,048 characters, obtained from the widget for this attempt, and
`submissionId`, a lowercase UUID the form makes once per filled-in request (missing or
malformed: `400` with `error.fields.submissionId`). It is required on purpose, so every stored booking is retry-safe. The
cost is at the rollout: the site is deployed after the API, so a form of the previous site (or a tab that was opened before
the new site) gets this `400` until the page is reloaded; nothing is stored then.
Validation failures return `400` `validation-failed` with `error.fields`. Every response is
the shared envelope `{ "data", "error", "trace" }` with an `X-Trace-Id` header (see the
[api-hosting README](../../shared/api-hosting/README.md)). After field validation the API
POSTs the secret and token to Cloudflare Siteverify with a ten-second timeout.
Only `success: true`, action `booking`, and an exact allowed hostname are accepted.
Rejected verification returns `403` `verification-failed`; provider errors/timeouts or malformed
responses return `503` `unavailable`. Neither stores a booking or produces a receipt. A successful
request returns `201`, with `Location: /bookings/{id}` and `data { id, status }`, and logs once only after Gmail
accepts the email. A failed email returns `503` without a receipt; the booking stays stored (see below). Client cancellation propagates through verification
and OAuth acquisition. Once Gmail submission starts, the API finishes reading the
response and records an accepted booking even if the visitor disconnects; the
original 15-second email deadline still applies. Provider timeouts or process
failure can leave delivery uncertain, so retrying can still produce duplicates.

The frontend prevents concurrent submissions, resets verification after every
attempt, and preserves form values on failure. Tokens expire and are single use;
obtain a fresh token for retries. Replay rejection is provided by Cloudflare and
may be eventually consistent. Idempotency of a booking comes from the `submissionId`
(below).

### Limits

| What | Limit |
|---|---|
| `name` | 200 characters |
| `organisation` | 200 characters |
| `email` | 254 characters |
| `phone` | 50 characters |
| `remarks` | 2,000 characters |
| Request body | 32 KB (32,768 bytes) |

The field limits hold for the public form, a reservation a manager adds and an edit. Text is counted as received,
without trimming, because it is stored untrimmed; longer text is `400 validation-failed` with the fields named in
`error.fields`. An existing booking with text over a limit must be shortened before a manager can save an edit; viewing
it and changing its status do not run this validation. A request body over the size limit is `413` in the same envelope,
with code `bad-request`.

## Storage and availability

Every booking that passes validation and verification is stored, before the mail is sent, in the
`booking-requests` collection of the project's `(default)` Firestore database. The document id is the
`submissionId`. The API uses the Firestore REST API with its Cloud Run account's token
(`Scpp.Shared.Firestore`); browsers never reach Firestore.

`POST /bookings`, in this order:

1. Validate (`400`), verify Turnstile (`403`, `503`).
2. Read the held dayparts for the date. Any chosen daypart that is held: `409 slot-unavailable`, with
   `error.fields.dayparts` naming them (in day order). Firestore unreachable: `503`.
3. Create the booking (`status: requested`) with "must not exist". The id is already taken by the same
   booking (every field the form sent equal): this is a retry, and the earlier document is used. Taken by
   a different booking: `409 submission-conflict`. Firestore unreachable: `503`.
4. Claim the mail: write `notificationClaimedAt` with the version that was read as the precondition, so of two requests
   that read the same version only one gets it. A booking whose claim is younger than two minutes, or that loses the
   claim, answers `503` (retryable) and sends nothing: that request's mail is being sent and its outcome is not known yet.
5. Mail the rental team. Failure: the claim is released and the answer is `503`; the booking stays stored with
   `teamNotified: false`, and a retry may send the mail at once.
6. Mark `teamNotified: true` and remove the claim, log the receipt (which gains `bookingId`) and answer `201`.

A retry of the same request (same `submissionId`, a new Turnstile token) therefore stores nothing twice, sends
the mail only if the first one was not accepted, never sends it while another request is sending it, and answers `201`
with the same id. Known edges: if marking `teamNotified` fails after the mail went out, the request still succeeds, the
claim stays, and a retry after its two minutes mails the team a second time (so does a claim that was never released,
when the process died after sending); and a retry can get `409 slot-unavailable` when another booking was approved for
the daypart in between. A `requested` booking holds nothing: two requests for the same daypart can both be stored, and the
approval (a later pull request) is the real guard.

### Statuses

`requested`, `approved`, `completed`, `rejected`, `cancelled`. Only `approved` and `completed` hold dayparts.
The public form only creates `requested` bookings; a manager can also add one as `approved`, and moves bookings through
the statuses (see [Managing reservations](#managing-reservations)).

### Dayparts

`ochtend` 08:00–12:00, `middag` 12:00–17:00 and `avond` 17:00–22:00, in the `Europe/Amsterdam` time zone.

The dayparts of a reservation must be consecutive: `ochtend` and `avond` without `middag` is `400` with
`error.fields.dayparts`, on the public form, when a manager adds a reservation and on an edit. A reservation is one
unbroken window, which one WebKey can open. A reservation stored with a gap before this rule stays as it is; its key
fails (a share has one period) and a manager takes over.

### Booking document (`booking-requests/{submissionId}`)

Other code reads and writes this collection, so the shape is a contract.

| Field | Type | Notes |
| --- | --- | --- |
| `id` | string | Same as the document id |
| `status` | string | One of the statuses above |
| `source` | string | `form`, or `manager` for a reservation a manager added by hand |
| `renter` | map | `name`, `organisation`, `email`, `phone` (strings; optional answers are empty) |
| `building` | string | `klein`, `groot`, `beide` or `terrein` |
| `groupType` | string | `family`, `school`, `business` or `other` |
| `date` | string | `yyyy-MM-dd`, the rental day: today or later, up to `9999-09-30` (the end of the day three months later must be a date that exists) |
| `dayparts` | array of string | In day order |
| `guests` | integer | |
| `remarks` | string | |
| `submittedAt` | timestamp | |
| `history` | array of map | `event` (`submitted`, `added`, `status-changed`, `undone` or `edited`) and `at` (timestamp); a manager's entries also have `by` (their e-mail address, lowercase), a status change or undo has `from`, `to` and optionally `comment` and `notified`, an added reservation has `to` |
| `teamNotified` | boolean | The rental team's mail was accepted |
| `notificationClaimedAt` | timestamp, absent when nobody holds it | When a request took the claim on the mail; a claim older than two minutes is abandoned and may be taken over |
| `expiresAt` | timestamp | End of the day three months after `date`, Amsterdam time; the TTL field. A rejected or cancelled booking gets the end of the day three months after the decision instead |

### Slot document (`booking-slots/{yyyy-MM-dd}-{daypart}`)

One document per held daypart, for example `2027-03-13-middag`, with no personal data. A slot exists exactly
while its booking is `approved` or `completed`. Creating it with "must not exist" is what makes a daypart
bookable once. The availability route only reads the collection; the management routes write it, in the same commit as the
booking.

| Field | Type | Notes |
| --- | --- | --- |
| `bookingId` | string | The booking that holds the daypart |
| `date` | string | `yyyy-MM-dd` |
| `daypart` | string | `ochtend`, `middag` or `avond` |
| `start`, `end` | timestamp | The daypart's bounds |
| `expiresAt` | timestamp | The booking's `expiresAt` |

Firestore deletes expired documents some time after `expiresAt`, so reads ignore a slot that has expired. A slot whose
`daypart` is not one of the three, or that does not match its id, is refused as an unusable answer (`503`), never skipped:
the site would otherwise disagree with the API about what is taken.

### `GET /bookings/availability?from=yyyy-MM-dd&to=yyyy-MM-dd`

Anonymous and read-only, `Cache-Control: no-store`. Both dates are included, at most 92 days. It answers
`200` with `data { from, to, taken: [{ date, daypart }] }`, sorted by date and then daypart. It never
discloses a booking id, renter, building or status. A missing, malformed, backwards or too long range is
`400` (`error.fields.from` or `to`); Firestore unreachable is `503`. CORS allows `GET`, `POST` and `PUT` from the
configured origins, with the headers `Authorization`, `Content-Type` and `If-Match`; `X-Trace-Id` is exposed.

## Managing reservations

The rental team lists, changes and adds reservations from `/beheer/reserveringen` on the website. Every route that is not
public needs an access token of the [auth API](../auth-api/README.md) with the permission `bookings.manage`.

### Authentication

Tokens are validated offline (ES256, with the key set of `{Booking:Auth:Issuer}/auth/jwks`) by
[`Scpp.Shared.Api.Authentication`](../../shared/api-authentication/README.md). A request without a valid token is `401`, a valid
token without the permission `403`. The fallback policy is "signed in, with an e-mail claim", so a route that nobody thought
about is closed: only `GET /`, `GET /bookings/availability` and `POST /bookings` allow anonymous callers, and a test walks the
routing table to keep it that way. A request for a route or a content type the API does not know also needs a token, because
the fallback policy applies before routing answers `404` or `415`.

### Routes

All bodies and answers are JSON in the shared envelope. A reservation (`data`) has `id`, `status`, `source`, `renter`,
`building`, `groupType`, `date`, `dayparts`, `guests`, `remarks`, `submittedAt`, `statusChange` (by, at, comment and
`notified` of the latest change or undo; absent until there is one), `history` and `revision`.

| Route | Does | Answers |
| --- | --- | --- |
| `GET /bookings?status=` | The reservations, optionally of one status, sorted by date, first daypart, `submittedAt` and id. Not paged. | `200`; `400` for an unknown status |
| `GET /bookings/{id}` | One reservation. | `200`, `404` |
| `PUT /bookings/{id}/status` | `{ status, comment, notify }`: moves the reservation to `status`. | `200`, `400`, `404`, `409`, `412`, `428`, `503` |
| `PUT /bookings/{id}` | Replaces all details: `name`, `organisation`, `email`, `phone`, `building`, `groupType`, `date`, `dayparts`, `guests`, `remarks`. Not the status. | `200`, `400`, `404`, `409`, `412`, `428`, `503` |
| `POST /bookings` | With a manager's token: adds a reservation by hand (below). Without one: the public form. | `201`, `400`, `401`, `403`, `409`, `503` |

An unknown id, an id that is not a lowercase UUID (never sent to Firestore) and a reservation past its `expiresAt` are `404`.

**Every change needs `If-Match`** with the quoted `revision` of the reservation the manager saw (the Firestore `updateTime`;
opaque). `428 precondition-required` without a usable header (missing, weak, a list or `*`), `412 precondition-failed` when the
reservation changed since. The answer of a change carries the new `revision`.

### Statuses and undo

Forward moves: `requested` to `approved`, `rejected` or `cancelled`; `approved` to `completed` or `cancelled`; `completed` to
`cancelled`. A move back is an **undo**, and is allowed only to the `from` of the latest history entry when that entry is a
status change, so only the latest change can be taken back, and not after an edit or another undo. It is recorded as `undone`.
Any other move is `409 transition-not-allowed`.

Repeating the change that was just made (same status and comment) changes nothing and answers `200`; the `If-Match` of the
repeat must be the revision of that change. With `notify` it mails the renter if that mail has not been accepted yet.
The same status with another comment is `409 transition-not-allowed`, and so is a repeat once anything else was recorded after
that change (an edit or another change), so an old comment is never mailed to an address that was changed since. `comment` is optional, at most 1,000 characters.

### Slots and the commit

A reservation holds its dayparts exactly while it is `approved` or `completed`. A change that takes or releases dayparts (an
approval, an undo into approved or completed, a cancellation, a rejection, an edit of the date or dayparts, or a reservation
added as approved) is **one Firestore commit**: the booking with an `updateTime` precondition, the new slots with "must not
exist" (a slot that has run out, or still names this booking, is written over with its version), and the released slots
deleted with their version only when they still name this booking. Two managers who approve for the same daypart cannot both
win. A daypart another reservation holds is `409 slot-taken` with `error.fields.dayparts`, before the commit or when the commit
loses the race. A commit that does not apply is looked at again: the booking is gone (`404`), has changed (`412`), or a slot
is held (`409`); anything else is `503` and nothing was stored.

### Adding by hand

`POST /bookings` with a manager's token takes the fields of the form without `turnstileToken`, and optionally
`status`: `requested` (the default) or `approved`, and `submissionId`. It gets that `submissionId` as its id, or a new one
(a lowercase UUID) when none is sent. `source: manager`, a history entry
`added` and no mail to the rental team or the renter. Approved takes the dayparts (`409 slot-taken`). The same validation as the
form applies, so a date in the past is `400`. With WebKeys on, a building reservation added as approved has its key scheduled in
the same create write and issued after that write succeeded, so a replay with the same `submissionId` never issues a second key. A request with an `Authorization` header is never treated as the public form: an
invalid token is `401`, one without the permission `403`. The public form refuses `status` (`400`).

A manager's page sends one `submissionId` per filled-in form, also when it retries after an answer was lost. The same id
with the same details (and the same manager) is the same addition: the answer is `201` with the reservation as it is now
(even when it was approved since) and nothing else is stored. The same id with other details, or for a reservation
that was not added by hand, is `409 submission-conflict`.

An **edit** is validated the same way, except that the date of the reservation may stay as it is when it is in the past, so a
reservation of last month can still be corrected. Sending the details it already has changes nothing and adds no history.

### Reservation WebKeys

With `Booking__WebKeys__Enabled=true`, approving a building reservation (status `approved`) saves the desired WebKey in the
same Firestore commit as the status change and issues the key (and the Bold user) inside the same request, so a manager can
preview the link before it goes out. The key is **mailed only when the reservation is completed**: completing it keeps the key
that was issued, marks the mail pending and sends it, and the completion mail then carries the link instead of the ordinary
status mail (the approval mail is the ordinary one). There is **no job and no retry**: if anything fails, the key is marked
`failed` and a manager handles the rental by hand (try again with the button, or arrange access in Bold); completing a
reservation whose key failed tries to issue it once more before it is mailed. Grounds-only bookings use the ordinary status
email. Existing approved or completed bookings appear as missing until a manager issues their key, and an approved one gets
its key when it is completed. `PUT /web-key/email` is refused (`409 web-key-not-available`) unless the reservation is completed.

**Key status** (`webKey.status`): `pending`, `ready`, `failed`, `revoking`, `revocation-failed`, `revoked`, plus
`not-needed`, `not-issued`, `missing`, `expired`, `disabled` and `url-unavailable` that are derived when listing. `disabled`
means WebKeys are switched off: an approved or completed building reservation that still has time left shows it (with `enabled: false`), and a
manager arranges access in Bold. A provider failure,
an unusable answer or running out of time is `failed`; there is no separate review status for the key. A failed revoke
after a cancellation, an undo or an edit is `revocation-failed`. **Mail status** (`webKey.emailStatus`): `pending`,
`sending`, `sent`, `review` (not confirmed, or the link could not be read back: a manager checks before mailing again) and
`none`. A key and a mail claim last 30 seconds. A request that dies in the middle of the work leaves its claim to expire;
listing then shows the key as `failed` (was issuing), `revocation-failed` (was revoking) or the mail as `review` (was
sending), so the manager's buttons appear.

**Time budget.** A call answers within 30 seconds, WebKey work included (`WebKeyBudgets`): the key work (revoke and issue)
must be done 20 seconds after the request started, or the key is `failed`. The last 8 seconds are a reserve to save the
outcome and build the answer: the mail must be done 22 seconds after the start and starts only when at least 6 seconds of
that remain, otherwise it stays `pending` and the page offers to send it. A call that runs out of time still answers `200`
with the saved change. Outcomes are saved even when the caller has gone. Every save after the work, and the read behind
it, is bounded by what is left of the request (at least one second); a save that is cut off leaves the claim to expire, and the
expired claim shows the state as described above. The access-conflict check of the answer is bounded the same way: when it
does not fit, the reservation is reported as "conflicts not checked", never as "no conflicts". A middleware stamps the
start of every request. The mail of a status change (the cancellation mail, for example) follows the same rules: it must be done
before the reserve and is not tried when less than the minimum is left, a mail that is cut off counts as not accepted
(`notified` false, and the page offers to send it again), and writing down that it was accepted is bounded like the other saves.

**What is tried when.** Only the change that scheduled the work processes it: a key whose work was abandoned (an expired
claim) is not picked up by an edit or status change of something else, but waits for `PUT /web-key` or `/web-key/email`.
An outstanding revocation (a key that was replaced or cancelled and whose old share is not confirmed deleted) is shown as
`revocation-failed` (`revoking` while claimed), also after the replacement period has ended, and the retry revokes it. While
WebKeys are switched off, an edit that changes the doors, date, dayparts or renter of a completed reservation clears the
usable key (no URL, no desired reference, mail `none`) but keeps the old reference and share id; once switched on, a retry
revokes the old share and then issues a new key.

The `webKey` field in a manager's list response contains status and email state. The manager's single-booking GET
also returns door labels, access periods and the current URL when ready. This response is private and uncached.
`PUT /bookings/{id}/web-key` issues or retries a key (or retries a revocation). `PUT /bookings/{id}/web-key/email` sends the
current URL again. Both routes require `bookings.manage` and the booking revision in `If-Match`. If an operation is
already running, a write returns `409 web-key-busy`.

The URL is encrypted with Cloud KMS before it is stored. Cancellation and undo hide the URL and revoke the share. An
edit to the doors, dates, dayparts or renter revokes the old share before a replacement is issued. A failed or interrupted
mail can have been accepted, so a manager reviews the email state before sending again.

**Bold.** The provider (`WebKeys/Bold/`, a copy of the parts of the access API's client it needs) gives each reservation a
temporary Bold user and one share for it. Renters have no Bold account, so the user is made for the reservation:
`POST /v2/users` with the renter's name (first name before the first space, the rest as last name, so "Jan de Vries" is "Jan"
and "de Vries"; one word is a first name only; control characters removed, each part cut to 100 characters), `externalId` the
key reference, `remarks` `Reservering {booking id}` and an `autoRemoveAfter` that covers the end of the rental from now: `WEEK`
when it is at most 7 days away, `MONTH` up to 28 days, otherwise `YEAR` (the share keeps `WEEK`, which counts after its own
end; a rental more than a year out is not covered). It has no e-mail address, phone number or
invitation, so Bold has nobody to invite or notify, and it is not a super user. Only the name goes to Bold, and the name is
not logged (a failed call logs its request with the name left out). The share is `POST /v2/shares` for that user:
`createWebKey` true, no permissions, no notifications, `autoRemoveAfter` `WEEK`, `externalId` the key reference, the start
and end as local Amsterdam date and time of the single unbroken period. One building is a share on its front door device
(`LargeFrontDoor` for `groot`, `SmallFrontDoor` for `klein`); both buildings are one share on the device group
`BothFrontDoors`. A reservation with more than one period fails.
The key reference (the external id of the user and the share) is `scpp-booking:{booking id}:{6 hex}` (56 characters).
We keep it within 57 characters based on successful access API shares; Bold accepts it. The production HTTP 500 ("Unknown
database error") of 2026-12-21 was not caused by the length: it was traced to a device group that does not exist (`18913`
instead of `1891` in `Booking__WebKeys__BothFrontDoors`). A replacement reference never equals the one of the
key it replaces, so that the old key is always revoked.

An issue is two steps, with a save in between. First the receiver: `GET /v2/users?externalId=` finds the user (none is created; a
listed user without an `externalId`, or more than one, is a failure). A found user is reused only while it is still the temporary
user: its `externalId` is the reference, its remarks are `Reservering {booking id}`, and no person is linked to it: its
`account` has no `firstName` or `lastName` (Bold gives every user an account with only an `id`, so that alone is not a link) and its
`invitation` is still an object (Bold clears it to `null` once a person accepts it; an expired one still counts as there), and it
has no e-mail address, no phone number and is not a super user. A type that Bold is not known to send for the account or the
invitation (a boolean, number, string or array) counts as a person. A user that fails any of this fails the key, and nothing
is made. The user's id is saved on the key
(`providerUserId`) **before** the share is made, so a share whose answer is lost can still be found, and a retry uses the saved
user as it is. Then the share: `GET /v2/shares?userIds=` lists the user's shares. Bold does not document its filters, so
the answer is checked here: only shares whose `externalId` is the reference count (others are left out and never deleted), and
a listed share without an `externalId` makes the lookup inconclusive. No share: it is made. Exactly one: it is taken over only
when it grants exactly what was asked, the same device or device group, that user as receiver, the four local date and time
values (`08:00` and `08:00:00` are the same) and no schedule. Anything else fails the key. The share id is kept on the key
(`providerShareId`), and both ids until the revocation is confirmed.

Revoking deletes the share by its stored id (`DELETE /v2/shares/{id}`, where `404` counts as gone) or, without an id, the share
found through the saved user (`userIds`) or, with no saved user, through `userExternalId`. Then the user is deleted: the saved
one (fetched first with `GET /v2/users/{id}`; `404` counts as gone), or the one the reference finds when it finds exactly one; with
several none is deleted. A user is deleted only while it is still the temporary user of the reservation (the same check as for
reuse), so a user that someone linked to a person's account, e-mail address or phone number is left alone, with `mismatch` logged,
and the share deletion decides. Each step of the user deletion is logged, to see why a user stays: the start (looked up by
`saved-id` only when the id is the one saved on the reservation, otherwise `reference`), `not-found` when Bold does not know the
user, the number of users when the reference does not find exactly one, and whether Bold accepted the deletion or answered `404`
(`already-gone`). For a `mismatch` the log names the failing checks (`externalId`,
`remarks`, `superUser`, `emailAddress`, `phoneNumber`, `account`, `invitation`), the names of the fields Bold returned with a value
and of those the API does not model, the JSON kind of `account` and `invitation` (`Null` for an explicit null, `missing` when
the field is left out) and the names of the keys of the account (`AccountKeys`); never a value, and never the contents of the
invitation, which hold the invite token and link. It counts as
revoked when the share is deleted or gone, when the lookup through the saved user finds none, or when no user exists under the
reference (nothing was ever made). Several users under the reference with no saved user and no share found is not revoked.
Once the share is gone a user that cannot be deleted is only logged, because the access is already gone and Bold removes the
user later. Any other failure or inconclusive answer is `revocation-failed`. Any link must be https on `boldsmartlock.com` or a
subdomain. Failed calls are logged once with the request and Bold's answer; the key, the link, the invitation and the body of a
success are never logged. The answer to a refused user creation can echo the renter's name, so only its status and error code
are logged.

Configuration: `Booking:WebKeys:Enabled`, `OrganizationId`, `LargeFrontDoor`, `SmallFrontDoor` and `BothFrontDoors`
(positive whole numbers), `KmsKey` (a CryptoKey resource name,
`projects/{project}/locations/{location}/keyRings/{ring}/cryptoKeys/{key}`) and the secret `BOOKING_BOLD_API_KEY_JSON`
(`{"key_id", "secret"}`). The Bold provider is registered only when WebKeys are enabled; then the host does not start when a
setting, the KMS key or the API key is missing or malformed, and the error never names the API key. See the [infrastructure guide](../../../infra/README.md#booking-webkeys) for
switching it on and the test on the test locks.

### Mail to the renter

Status mail follows the manager's notify setting. When WebKeys are enabled, the completion email for an eligible
building rental contains the WebKey and is sent automatically when the reservation is completed (the key itself is issued on approval, or at that moment for a reservation that has none yet) (when the call has time left; see the time budget above). The mail is plain Dutch text that addresses the renter as *u*, from `BookingEmail:From`
with `Reply-To` set to `BookingEmail:To`, one text per new status: goedgekeurd (the agreement follows), afgewezen,
geannuleerd and afgerond (thanks, all set); with the manager's comment as *Toelichting*. An undo uses the text of the status
it returns to, under the subject "Uw reservering ... is gewijzigd". One attempt is made per change, after the change is
stored; the history entry has `notified` (false when asked for and not accepted, true when accepted, absent when not asked)
and the answer is `200` either way. Repeating the same change with `notify` mails again until it is accepted. Two repeats at
the same moment can mail twice; there is no claim for this mail. When the mail was accepted but marking `notified` in the
history failed (tried once more), the answer still says `notified: true`, so the page does not offer a retry; if storage
could not be updated, a later read shows `notified: false` and a retry could mail again, which is the one known edge.

The mail to the rental team about a new request links to the reservation: `BookingEmail:ManageUrl` and the booking id, `{ManageUrl}/{id}`
(`https://blokhutdewildert.nl/beheer/reserveringen/{id}`), the way the access API's mail links to a request.

### Retention

`expiresAt` is the end of the day three months after the date, as before. Rejecting or cancelling a reservation sets it to the
end of the day three months after that decision (and its slots are released); undoing out of rejected or cancelled sets it back
to three months after the date, and editing a rejected or cancelled reservation leaves it as it is. A slot takes the
`expiresAt` of its booking.

### Access conflicts

A reservation that holds its dayparts (approved or completed, as the slots rule says; a requested one holds nothing, so the check
first runs when it is approved) and has not ended is checked
against the access requests of members, so the rental team sees that someone is let in during the rental. The API reads the
collection `access-requests` of the [access API](../access-api/README.md#reservations), which it never writes to, with a
field mask: only `status`, `start` and `end` of a document are returned, so nothing personal (requester, reason, locks)
passes through this API. That is a contract with the access API, which has a test for the three fields. It is one query,
`status IN (pending, approved)`, so the answer is one snapshot: a decision that changes while the check runs cannot hide a request
from it. A request that has ended is dropped here.

The blocked period of a reservation is the same calculation as the access API makes from the slots: each daypart from an hour
before it starts to an hour after it ends, merged where windows overlap or touch (a touching period does not conflict). Both
projects run the same cases (`BlockedPeriodCases.cs`, identical in both test projects).

- `accessConflicts` on a reservation: `[{ requestId, status, start, end }]` with `status` `pending` or `approved` and `start`
  and `end` as UTC instants, soonest first; absent when there is none. It is computed when the reservation is read, listed,
  edited or its status is changed, and never stored.
- **It fails closed.** When the access requests cannot be read (or one has an unexpected shape) the answer is still `200`,
  and every reservation that would have been checked carries `accessConflictsUnavailable: true` instead, so a failed check
  never looks like "no conflicts". The flag is on each reservation because the list is a bare array in the envelope.
- Nothing is changed or refused because of a conflict: the manager decides.

### Logs

The logs hold the booking id, the new status, the kind of mail and Gmail's message id or a failure category: never a name,
address, comment or request body. A failed conflict check logs its failure category only.

## Local development and validation

Create a separate Managed development widget allowing `localhost` and
`127.0.0.1`. Supply its public key as `BOOKING_TURNSTILE_SITE_KEY` to the foundation
frontend process. Keep `TURNSTILE_SITE_KEY` configured for the contact widget.
The API also needs `Booking__Firestore__ProjectId`. In Development only, set
`Booking__Firestore__EmulatorHost=localhost:8080` to use a local Firestore emulator
(`gcloud emulators firestore start --host-port=localhost:8080`) instead of the real database.
Supply the development booking secret only to the API as
`BOOKING_TURNSTILE_SECRET_KEY`, with `Turnstile__AllowedHostnames__0=localhost`
and optionally index `1` for `127.0.0.1`.

Run the API from the repository root with those environment values injected:

```sh
dotnet run --project src/foundation/booking-api/src/Scpp.Foundation.Booking.Api -- --environment Development --urls http://localhost:5080
```

In the foundation app, run `npm start` with the site keys set. The development
configuration targets port 5080; the API permits `http://localhost:4200`.
Local builds permit absent site keys. Use `REQUIRE_TURNSTILE_SITE_KEY=true` to
exercise release-key checks. Automated tests mock the widget and Siteverify.
Official dummy keys cannot pass strict action/hostname checks unchanged; use real
development keys for end-to-end testing rather than bypassing verification.

Before release, submit a valid form at `/reserveren` using a real token and confirm
`201`, a stored booking, delivery to the rental mailbox, correct Reply-To, and one receipt. Check missing/invalid tokens, expiry, fresh-token retry,
and replay rejection after redemption propagation. Live verification remains
a separate check requiring a configured frontend URL and real widget tokens.

## Gmail configuration and rollout

Sending goes through the shared [Gmail library](../../shared/gmail/README.md), which holds the OAuth token
cache, the send call and the message encoding; this API builds the Dutch text and logs the outcome.

Notifications use `From: "Blokhut De Wildert" <noreply@blokhutdewildert.nl>` (the name is fixed in the code, and so is
it on the status mails to renters), `To: bestuur@blokhutdewildert.nl`, and the applicant's
validated address as `Reply-To`. The Dutch plain-text message includes every booking
field and says the request still needs confirmation. No applicant confirmation is sent.
Gmail acceptance is not a guarantee of inbox delivery. There is no durable queue,
automatic send retry, or application-level deduplication: a timeout after Gmail
acceptance can produce a duplicate if the visitor retries. Email authentication and
sending share a 15-second deadline, after Turnstile's ten-second deadline.

### Workspace and OAuth setup (administrator, once)

1. Use **noreply@blokhutdewildert.nl as a Gmail-enabled Workspace mailbox** (the access API sends from it too), not a group or
   forwarding alias. Confirm `bestuur@blokhutdewildert.nl` can receive its messages, including
   any group posting restrictions. Verify the domain's existing Google SPF, DKIM,
   and DMARC setup; no additional email provider is introduced.
2. In an organization-owned Google Cloud project, enable **Gmail API** and configure
   an **Internal** OAuth app, permitted by Workspace API access controls. Terraform
   enables Gmail API in `websites-514515`; if the OAuth client belongs to a different
   organization-owned project, enable it there too. An external app in Testing can
   issue refresh tokens that expire after seven days and is unsuitable here.
3. The shared OAuth app is named **De Wildert / P&P APIs**. Under Clients, create a
   **Web application** client for the booking sender. Add
   `https://developers.google.com/oauthplayground` as its authorized redirect URI.
   Under Data access, add `https://www.googleapis.com/auth/gmail.send`.
   Future contact email can use another client within the same app.
4. In [OAuth Playground](https://developers.google.com/oauthplayground), select
   **Use your own OAuth credentials** and enter that client's ID and secret. Use
   server-side flow, offline access, and consent prompting. Request **only**
   `https://www.googleapis.com/auth/gmail.send`, authorize as **noreply@blokhutdewildert.nl**,
   then exchange the code. Confirm the granted scope is Gmail send only.
5. Save these fields in a protected JSON file outside the checkout, using the same
   Web client's credentials and its refresh token:

   ```json
   {"client_id":"<own OAuth client ID>","client_secret":"<own OAuth client secret>","refresh_token":"<noreply mailbox refresh token>"}
   ```

   Mailbox read access, Cloud Platform scope, and domain-wide delegation are
   unnecessary. Use gcloud only for the operator's Secret Manager upload, not for
   mailbox authorization: its ADC login requests additional Cloud and identity
   scopes. Cloud scope can expose any effective project, organization, or billing
   permissions, including inherited grants. Do not assume a mailbox has no effective
   Cloud permissions just because it has no explicit project-level role.
   Keep values out of command arguments, chat, GitHub secrets, images, and Terraform state.

### Runtime secrets and deployment

The runtime requires `BookingEmail__From`, `BookingEmail__To`, and
`BOOKING_GMAIL_OAUTH_JSON` at startup in every environment. Startup validates the
configuration locally; it does not test Google credentials. Development uses a
separate authorized test mailbox/secret. Automated tests stub Google and need no
real credentials.

Terraform manages the `booking-gmail-oauth` container, booking runtime reader
grant, secret attachment, and sender/recipient settings. CI applies infrastructure
changes after approval in the `infrastructure` environment. Credential values are
uploaded separately and stay outside Git, GitHub Actions, and Terraform state.
Cloud Run requires an enabled secret version when a revision starts.

To upload authorized credentials to the provisioned container, use the operator's
Google Cloud account with secret-version upload permission. In PowerShell, replace
the credential-file path with the protected JSON file saved above:

```powershell
gcloud auth login
$bookingCredentialFile = "C:\secure\booking-gmail-oauth.json"
gcloud secrets describe booking-gmail-oauth --project=websites-514515 --format="value(name)"
gcloud secrets versions add booking-gmail-oauth --project=websites-514515 --data-file="$bookingCredentialFile"
gcloud secrets versions list booking-gmail-oauth --project=websites-514515 --filter="state=ENABLED" --format="table(name,state,createTime)"
```

The sender mailbox needs no Cloud IAM roles. Application CI deploys API images;
its image deployer cannot read the OAuth secret. Set `BOOKING_API_BASE_URL` only
when the deployed API has its required configuration and email delivery is verified.

After a successful upload, remove the local credential file according to the
operator's credential-handling policy while preserving the active Gmail grant.
To replace an existing broader ADC credential, authorize a separate Gmail-only
OAuth client, upload a new secret version, and deploy a new API revision. After
delivery is verified, disable superseded secret versions and retire the old OAuth
client once no other workload uses it. Updating these docs or rotating an access
token does not reduce the scope of a previously issued refresh token.

`GET /` still returns `Booking API` and does not send email.

Use a development frontend targeting the deployed API, from a configured CORS and
Turnstile hostname, to make one controlled request with a fresh real token. Confirm
`200`, one notification in `bestuur@blokhutdewildert.nl`, all fields and accents, and that Reply
targets the applicant. Inspect the `Booking email accepted by Gmail` event and one
booking receipt. Simulate provider failure in automated tests, never by breaking
production credentials. Then set **repository Actions variable**
`BOOKING_API_BASE_URL=https://booking-api-979979719406.europe-west4.run.app` and
rebuild/deploy the foundation website. The variable is public build configuration;
it is not a secret. Nx includes it in the frontend build inputs. Check `/reserveren`
on the deployed site with a final controlled submission.

Changing a repository variable does not start a build. Run **CI → Run workflow →
main** with **sites_only** enabled to rebuild/deploy the websites. The CLI equivalent is:

```powershell
gh workflow run ci.yml --repo=scppnl/website --ref=main -f sites_only=true
```

This selects websites for both checks and deployment, with no API image build or
publication and no API version bump. The default full manual run still selects all
projects and requires unused tags for every API it publishes.

### Failures, rotation and rollback

On `503`, the form retains its values and requires a fresh Turnstile token. Operational
warnings log only `FailureCategory` (OAuth rejection, Gmail rejection, Gmail 401,
network, timeout, or invalid response). An OAuth rejection names Google's reason when it is a known one:
`oauth-rejected-invalid-grant` means the refresh token expired or was revoked (repeat the mailbox consent and upload a
new secret version), `oauth-rejected-invalid-client` means the OAuth client is gone or its secret is wrong (check the
client and the secret), and plain `oauth-rejected` means Google gave no known reason; provider bodies and tokens are never logged
or returned. A Gmail 401 invalidates only the rejected cached token, allowing the
next submission to acquire a fresh one; the API does not retry the failed email.
Use Cloud Run request/error logs and these warnings to investigate persistent failures.
Check Workspace authorization, mailbox status, and Gmail quota; a revoked grant
requires repeating the mailbox consent flow. Store a replacement refresh token as a
new secret version, then create a new Cloud Run revision (a redeploy reads `latest`).
Existing instances cache access tokens until one minute before expiry.

For persistent failures, clear `BOOKING_API_BASE_URL` and run the websites-only
workflow to disable submissions. Repair credentials or move API traffic back to a known good
revision whose email delivery has been verified. Verify actual delivery before
restoring the variable and rebuilding the frontend.

References: [Gmail sending](https://developers.google.com/workspace/gmail/api/guides/sending),
[Google OAuth](https://developers.google.com/identity/protocols/oauth2), and
[OAuth Playground](https://developers.google.com/oauthplayground).
