# Reservation WebKeys: decisions of 2026-12-20

Status: decided, not implemented. Applies to the booking API (`src/foundation/booking-api`), the foundation site's
reservation pages and `infra/production/booking-web-keys.tf`. The Bold facts below come from the Bold API
documentation (<https://apidoc.boldsmartlock.com/>, `openapi.yaml`).

## 1. No scheduled recovery job

The booking API creates, revokes and mails a WebKey only inside a manager's request: completing, cancelling, undoing or
editing a reservation, or the WebKey buttons (`PUT /bookings/{id}/web-key` and `.../web-key/email`). Nothing retries in
the background. Anything left unfinished stays visible on the reservation until a manager retries it.

To do when this is built:

- Remove the `booking-web-keys` Cloud Run job, its Cloud Scheduler job, the scheduler service account and its IAM
  binding. Remove `booking_web_key_job_image`, and give Terraform another way to switch WebKeys on (today that
  variable is the switch).
- Remove `--process-web-keys` from `Program.cs` and remove `WebKeyBatch`. Update the booking API README and the
  infrastructure guide.
- Make every unfinished state recoverable from the manager's page. Today some states have no button:
  - a key stuck in `pending` or `revoking` after an interrupted request;
  - a mail stuck in `pending` (for example when Cloud KMS could not decrypt the link) or `sending`.
- `RetryAfter` only paced the job. Check that it does not block a manager's retry.

Accepted risk: when revoking fails after a cancellation, an undo or an edit, the old link keeps opening the doors for
the booked hours until a manager presses "Intrekken opnieuw proberen". Nobody is alerted. The manager sees
"Intrekken mislukt" on the reservation.

The previously found risk of the job's image falling behind the API's image no longer applies.

## 2. Renters have no Bold account

Unlike an access request, where the API looks up the requester's existing Bold user, a renter is not a Bold user and
gets no Bold account. The WebKey link, which works without the app, is the renter's only access.

Bold requires a receiver on every share, and it must be a user: a WebKey on a share to a user group is refused ("Web key
not allowed for user groups"). The receiver is therefore a Bold user that the foundation owns, not the renter.

Open, to settle on Bold's staging server (`staging.boldsmartlock.com`) before building:

- **One placeholder user** (for example "Huurder Blokhut") that receives every reservation's share. Bold refuses
  duplicate shares by `externalId` only (`DuplicateShareExternalId`), so this may work. Check that several overlapping
  shares with WebKeys can go to the same user.
- **Or one user per reservation**, created with `POST /v2/users` without an invitation, and removed with the share.

Shares are created with `createWebKey: true`, `sendNotifications: false` (the booking API sends the renter's mail),
`autoRemoveAfter: "WEEK"`, no permissions, and `externalId` set to the WebKey reference.

## 3. Reservations have no gaps between dayparts

The dayparts of a reservation must follow one another. Morning and evening without the afternoon (`ochtend` +
`avond` without `middag`) is not allowed. Every WebKey is therefore one unbroken window, which a single Bold share
(`startDate`/`startTime` to `endDate`/`endTime`) can express.

To do when this is built:

- Refuse non-consecutive dayparts when a reservation is submitted and when a manager edits one: in the booking API
  validator (`400` on `dayparts`) and in the site's forms.
- Find out whether stored reservations with a gap exist, and decide what happens to them.

The WebKey code can then drop its support for several periods.

## 4. One 30-second budget for the whole booking call

Cloud Run ends a request after 30 seconds. Every booking API call that touches a WebKey must answer within that budget,
counted from the start of the request. The budget covers Firestore, Bold, Cloud KMS and Gmail together.

- Save the reservation change first. Then give the WebKey work only the time that is left, keeping enough of the
  budget to record the outcome and to answer.
- When time runs out, stop and record the outcome: `failed`, or `pending` when it is not known whether Bold made the
  share. Answer `200` with the saved reservation and the key's current state, never `504`. The manager's page shows
  the state and offers the retry.
- A retry finds out whether an earlier create reached Bold by its `externalId` (a duplicate is refused, and
  `GET /v2/shares` lists `externalId`). It never makes a second key.
- Do not start the mail when too little time is left for it. A mail whose outcome is unknown stays in `review`, as
  it does today.

## Still to confirm against Bold before building

- The production host of WebKey links. The documentation shows only staging,
  `https://webkey-staging.boldsmartlock.com/{uuid}`. The API shares only links on that host.
- That `GET /v2/shares` returns `webKey`, so that the link can be recovered after a lost answer.
- That deleting a share makes its link stop working. `GET /v1/web-keys/{uuid}` should then answer `404`.
- That the organization and both front doors have the `webKeys` feature.
- A Bold device group holding both front doors, for reservations of both buildings. A share has one source: one
  `deviceId` or one `deviceGroupId`.
