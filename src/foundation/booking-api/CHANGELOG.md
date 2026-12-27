# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.3.13] - 2026-12-27

### Changed

- A booking's name and organisation can be at most 200 characters, the phone number 50 and the remarks 2,000, both for a
  new request and when a manager adds or edits a reservation. Longer text is refused with `400 validation-failed`, naming the
  fields. A stored booking with longer text must be shortened before a manager can save an edit.
- A request body over 32 KB is refused with `413`.

## [1.3.12] - 2026-12-23

### Changed

- A booking can be for at most 65 guests instead of 45, both for a new request and when a manager edits a reservation.

## [1.3.11] - 2026-12-23

### Changed

- Rebuilt because the root solution gained the shared Google groups library. This API does not use it and is unchanged.

## [1.3.10] - 2026-12-22

### Fixed

- A cancelled reservation's temporary Bold user is now deleted, and a retry now reuses the user it finds by the reference.
  Bold gives every user it makes an `account` object with only an `id`, and the API took any account for a linked person, so
  it never deleted a temporary user and a reuse always failed with `mismatch`. A user now counts as linked to a person only
  when its `account` carries a `firstName` or `lastName`, or when its `invitation` is null or missing (Bold clears it once a
  person accepts it): only an invitation object counts as outstanding, and an expired one is not a link. A type Bold is not
  known to send for either field (a boolean, number, string or array) counts as a person, so such a user is never deleted or
  reused. The other checks are unchanged.
- The `mismatch` log now also tells the keys of the account (`AccountKeys`) and the JSON kind of the invitation
  (`InvitationKind`: `Object`, `Null` or `missing`), and its fields present list names every field that came back with a
  value, whatever the ownership checks say. It never logs values: the invitation holds the invite token and link, so its
  contents are neither logged nor kept.

## [1.3.9] - 2026-12-22

### Changed

- Deleting the temporary Bold user of a cancelled reservation now logs every step, to find out why the user stays in the Bold
  portal while its share is gone. It logs that the deletion starts (looked up by `saved-id`, only when the id is the one saved
  on the reservation, otherwise by `reference`), that Bold does not know the user (`not-found`), whether Bold accepted the
  deletion or answered 404 because the user was already gone (`already-gone`), and how many users the reference found when it
  is not exactly one. When the user is no longer the temporary user of the reservation (`mismatch`), the log names the checks
  that failed (`externalId`, `remarks`, `superUser`, `emailAddress`, `phoneNumber`, `account`), the modelled fields Bold
  returned with a value, the names of the fields Bold returned that are not modelled, the JSON kind of `account` (`Null` for
  an explicit null, `missing` when Bold left the field out), and whether the external id and the remarks matched. No value is
  logged: no name, remarks, e-mail address, phone number, account contents or external id. Behaviour is unchanged.

## [1.3.8] - 2026-12-21

### Changed

- The WebKey (with its Bold user) is now issued when a reservation is approved, so a manager can preview the link before it
  goes out. It is mailed only when the reservation is completed: completing keeps the key that was issued, issues it first
  when it is missing or failed, and sends the completion mail with the link. The approval mail stays the ordinary status mail.
- `PUT /bookings/{id}/web-key/email` now requires a completed reservation (`409 web-key-not-available` otherwise), and the
  list shows `missing` for an approved reservation that has no key yet.
- The key is revoked as before when the reservation is rejected, cancelled or undone back to requested; undoing a completion
  keeps it.
- A reservation that a manager adds as approved (`POST /bookings`) has its key scheduled in the same write and issued after a
  new reservation was stored, so it no longer shows `missing`. Sending the same `submissionId` again issues nothing more.
  The create write now includes the `webKey` field.

### Fixed

- Completing a reservation again after it was undone issues and mails what the earlier completion left over: a key that
  failed, or a link that stayed `pending` (for example after a timeout). Before, the state looked unchanged and nothing was
  tried. An edit of something else still leaves abandoned work alone.
- Repeating the status change of a completion whose ordinary mail failed, after WebKeys were switched off, mails that
  ordinary mail again. Before, the key made at approval hid the failed mail, so the retry answered 200 without sending.

## [1.3.7] - 2026-12-21

### Fixed

- Cloud KMS encrypt and decrypt now send only the fields of their own request (`plaintext` and `additionalAuthenticatedData`
  for encrypt, `ciphertext` and `additionalAuthenticatedData` for decrypt). Both used one shared body that also wrote a `null`
  for the other field, which Google rejects as an unknown field with status 400, so no WebKey link could be stored.
- The README and the `WebKeyReference` summary now record that the Bold 500 "Unknown database error" on `POST /v2/shares`
  for a reservation of both buildings on 2026-12-21 came from the configured device group `18913`, which does not exist,
  not from the length of the key reference (the shorter reference of 1.3.6 stays, Bold accepts it). The configuration is
  corrected to `1891` in the infrastructure separately.
- A failed Cloud KMS call now logs Google's error status and the names of the violated fields, for example
  `INVALID_ARGUMENT; fields plaintext`. The error message and descriptions are never logged, because Google can echo the
  request, whose plaintext is the WebKey link.

## [1.3.6] - 2026-12-20

### Fixed

- The WebKey reference, which is the external id of the Bold user and share, is now `scpp-booking:{booking id}:{6 hex
  characters}`, 56 characters, instead of ending in a 32 character GUID (82 characters). Bold answered `POST /v2/shares` with
  a 500 "Unknown database error" for the longer external id; we suspect the length contributed to that failure, which Bold has
  not confirmed. The 57 character limit is a conservative application limit based on successful access API shares, not a
  documented Bold cutoff. Keys that were already issued keep their old reference.
- A replacement reference is drawn again while it equals the active provider reference (or the one that was wanted before), so
  the old key is always revoked before the new one is issued, also in the 1 in 16,777,216 case that the suffix repeats.

## [1.3.5] - 2026-12-20

### Added

- With WebKeys switched off, a completed building reservation that still has time left shows the key status `disabled` (with
  `enabled: false` and mail status `none`), in the list and in the single reservation, so a manager sees that no digital key
  was made and arranges access in Bold. Other reservations still show no key.

## [1.3.4] - 2026-12-20

### Added

- A Bold provider for reservation WebKeys. A reservation of one building is one Bold share with a WebKey link on that
  building's front door, a reservation of both buildings one share on the device group with both front doors. Renters have no
  Bold account: each reservation gets a temporary Bold user, named after the renter, which Bold removes by itself, and the share
  goes to that user. Only the name goes to Bold (no e-mail address, phone number or invitation), and the renter gets only the
  link. It is registered only with `Booking__WebKeys__Enabled=true`, which then also needs `Booking__WebKeys__KmsKey`,
  `OrganizationId`, `LargeFrontDoor`, `SmallFrontDoor` and `BothFrontDoors`, and the secret `BOOKING_BOLD_API_KEY_JSON`.
- A budget for the WebKey work: a booking call answers within 30 seconds, the key work must be done after 20 seconds and the
  renter mail starts only with 6 seconds left; the mail otherwise stays `pending`.

### Changed

- A WebKey is tried once, inside the booking call. A provider failure or running out of time marks the key `failed`, and a
  manager handles the rental by hand. The key status `review` is gone. A link that cannot be read back at mail time leaves the
  mail on `review`. A key or mail whose claim expired (a dead request) shows as `failed`, `revocation-failed` or mail `review`.
  The claim lasts 30 seconds instead of two minutes.
- The dayparts of a reservation must be consecutive. `ochtend` and `avond` without `middag` is `400` on `dayparts`, on the
  public form, when a manager adds a reservation and on an edit. Stored reservations with a gap are unchanged.

- The Bold share id is kept on the key (`providerShareId`) and revoking deletes that share, and then the temporary user. A
  share without a stored id is found through the user's external id. When nothing exists under the reference, nothing was
  ever made and the key counts as revoked; an inconclusive lookup is `revocation-failed` for a manager. Once the share is gone, a
  user that cannot be deleted is only logged, because Bold removes it later.
- An issue looks before it creates: it reuses the user under the reference, and takes over the one share under it only when its
  device or device group, receiver (that user), four date and time values and (empty) schedule are exactly what was asked;
  two shares, or one that differs, fail the key. The lists of Bold are checked here too: only shares with exactly the
  reference as external id are used or deleted, and a listed share without an external id is inconclusive.
- The last 8 seconds of the 30 second call are a reserve: the mail must be done before it, saves after the work are bounded
  by the time left, and the access-conflict check of the answer reports "not checked" when it does not fit, so the call
  answers `200` in time instead of ending in a gateway timeout after the change was saved.
- The temporary user's id is saved on the key (`providerUserId`) before the share is made, and an issue is two provider steps:
  the receiver, then the share. A share whose answer is lost is found through the saved user, also when the user's external id
  was changed in Bold, and a retry uses the saved user as it is. Users are deleted by the saved id, or by the reference only
  when it finds exactly one user, and a share is only taken to be absent when the lookup was exact.
- A user is deleted on revoking only while it is still the temporary user of the reservation (fetched first when its id was
  saved); a user that someone linked to an account, e-mail address or phone number is left alone and the share is still deleted.
- A user found under the reference is reused only while it is still the temporary user: the reservation's remarks, and no linked
  account, e-mail address, phone number or super user. Otherwise the key fails and no share or user is made.
- The user's `autoRemoveAfter` covers the end of the rental: `WEEK` up to 7 days away, `MONTH` up to 28 days, otherwise `YEAR`.
  The share keeps `WEEK`.
- A refused user creation logs only its status and error code, as Bold can echo the renter's name in the message.
- The mail of a status change, such as the cancellation mail that follows a slow revocation, is bounded by the same budget: it
  is not tried with too little time left, and a mail that is cut off counts as not accepted, so the call answers in time.
- With WebKeys enabled the host does not start without a valid `Booking__WebKeys__KmsKey`.
- An edit or status change no longer processes a key whose work was abandoned; it waits for the manager's retry.
- With WebKeys off, an edit that changes the access of a completed reservation clears the usable key and keeps the old
  reference and share id, so the old share is revoked before a replacement is issued once WebKeys are on again.
- An outstanding revocation is shown as `revocation-failed` (`revoking` while claimed) instead of `expired`, and the retry
  revokes it, also after the replacement period has ended.

### Removed

- The scheduled recovery of WebKeys: `--process-web-keys` and its Cloud Run job and scheduler.

## [1.3.3] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.3.2] - 2026-12-14

### Added

- Prepare one WebKey per completed building reservation, with manager-only access to the link and automatic renter
  mail when the key is ready. Live activation requires a verified Bold provider.

## [1.3.1] - 2026-12-13

### Changed

- Reservation mails, to renters and to the rental team, show *Blokhut De Wildert* as the sender instead of only
  `noreply`. The address (`BookingEmail__From`) and the Reply-To are unchanged. The name is fixed in the code, so the
  infrastructure does not change.
- Rebuilt on Scpp.Shared.Gmail 1.0.2.

## [1.3.0] - 2026-12-13

### Changed

- The mail to the rental team about a new request links to the reservation itself, `{BookingEmail:ManageUrl}/{id}` (for
  example `https://blokhutdewildert.nl/beheer/reserveringen/{id}`), instead of to the list, like the access API's mail does for
  a request. The text is the same too: "Bekijk de aanvraag en keur hem goed of af op …", and a reply goes to the renter. A
  retry of a request whose mail failed links to the same reservation. `BookingEmail__ManageUrl` stays the address of the
  list. Signing in leads back to the reservation with auth API 1.1.2 and foundation site 1.2.1 or later.

### Fixed

- A submission id has to be a lowercase UUID to the last character. The pattern ended in `$`, which also matches before a final
  newline, so a direct API client could store a reservation under `{uuid}\n`; the link in its mail would then end in `%0A` and
  signing in would not lead back to it. Such an id is now answered with `400`. The site's form sends clean ids and is not
  affected. The same pattern checks the id in the address of a read or a change: that answer is still `404`, but the id is no
  longer looked up.

## [1.2.2] - 2026-12-13

### Changed

- Reservation mails are sent from `noreply@blokhutdewildert.nl` (`BookingEmail__From` in the production infrastructure), the
  mailbox the access API sends from. The credential in `booking-gmail-oauth` must be authorized as that mailbox.
- Rebuilt on Scpp.Shared.Gmail 1.0.1: when a reservation mail fails because Google refuses the OAuth credentials, the
  warning says why (`oauth-rejected-invalid-grant`, `oauth-rejected-invalid-client` or `oauth-rejected-unauthorized-client`)
  instead of only `oauth-rejected`. The answer is still `503` and the reservation is still stored.

## [1.2.1] - 2026-12-13

### Changed

- Notifications about new reservation requests go to `bestuur@blokhutdewildert.nl` instead of `verhuur@scpp.nl`
  (`BookingEmail__To` in the production infrastructure). Renter mails use it as Reply-To.

## [1.2.0] - 2026-12-13

Reads `status`, `start` and `end` of the access API's `access-requests`, which the access API already writes.

### Added

- A reservation that holds its dayparts and has not ended carries `accessConflicts` (`requestId`, `status`, `start`, `end`)
  for the pending and approved access requests that overlap its blocked period. The API reads `access-requests` with a field
  mask, so nothing personal passes through it. Nothing is refused or changed. When the access requests cannot be read, the
  reservation carries `accessConflictsUnavailable: true` instead, so a failed check never looks like "no conflicts".

### Changed

- Rebuilt on Scpp.Shared.Firestore 1.0.0, which adds the field mask.

## [1.1.1] - 2026-12-12

### Changed

- Rebuilt on Scpp.Shared.Firestore 0.1.1, which adds transactions and a query by document id that the API does not use. The API is unchanged.

## [1.1.0] - 2026-12-12

Needs `Booking__Auth__Issuer`, `Booking__Auth__Audience`, `Booking__ManagePermission` and `BookingEmail__ManageUrl`
(Terraform sets them, and grants `bookings.manage` in the auth API): apply Terraform before this image is deployed, or the
API does not start. The page `/beheer/reserveringen` comes with foundation site 1.1.0.

### Added

- Managers (token with `bookings.manage`) can list and read reservations (`GET /bookings`, `GET /bookings/{id}`), change their
  status with undo and an optional mail to the renter (`PUT /bookings/{id}/status`), replace their details
  (`PUT /bookings/{id}`) and add one by hand (`POST /bookings` with a token). Changes need `If-Match` (`428`, `412`).
- A manager's `POST /bookings` takes an optional `submissionId` (a lowercase UUID, which becomes the id). The same id with
  the same details is the same addition: a retry answers `201` with the reservation as it is, without storing another one;
  the same id with other details is `409` `submission-conflict`.
- Approving, completing, undoing, cancelling, rejecting and editing take and release the slots in one Firestore commit with
  preconditions: two approvals for one daypart cannot both succeed (`409` `slot-taken`).
- A rejected or cancelled reservation is kept three months after the decision.
- The mail to the rental team links to `BookingEmail:ManageUrl`.
- CORS allows `PUT` and the headers `Authorization` and `If-Match`.

### Changed

- A status change can be sent again (same status and comment) only while it is the latest entry of the history; after an
  edit or another change it is `409` `transition-not-allowed`, so an old comment is never mailed to a new address.
- When the mail was accepted but the history could not record it, the answer still says `notified: true` (the history
  update is tried once more); a reload may then show the mail as unsent if storage still says so.
- A history entry that has no `from`, `to` or `notified` is read back without them instead of as the first status.
- Every route that is not `GET /`, `GET /bookings/availability` or `POST /bookings` needs a signed-in user; a request with
  an unknown route or content type without a token is `401` instead of `404` or `415`.

## [1.0.5] - 2026-12-12

Needs `Booking__Firestore__ProjectId` (Terraform sets it): apply Terraform before this image is deployed, or the API does
not start. The website sends `submissionId` from foundation site 1.0.12. `submissionId` stays required: a form of the
previous site gets `400` from this API until the new site is live, and from tabs that were open before it until they are
reloaded. A booking that fails that way is not stored; the renter can send it again after a reload.

### Added

- Bookings are stored in the `booking-requests` collection of Firestore, as `requested`, under the `submissionId` of the
  form. The booking and slot documents are documented in the README.
- `GET /bookings/availability?from=yyyy-MM-dd&to=yyyy-MM-dd` lists the dayparts (`ochtend`, `middag`, `avond`) that are
  held, for anyone, up to 92 days at a time. It names no booking and no renter and is never cached.
- `POST /bookings` refuses a daypart that is held with `409` `slot-unavailable` and `error.fields.dayparts`, and a
  `submissionId` that was used for another booking with `409` `submission-conflict`.
- The booking receipt log has the `bookingId`.
- The mail to the rental team is claimed in the booking (`notificationClaimedAt`, with a two-minute lease) before Gmail
  is called, so two overlapping requests for one booking send one mail and log one receipt. The request that does not
  get the claim answers `503` and can be sent again; a failed mail releases the claim at once.

### Fixed

- A date after `9999-09-30` is a `400` with `error.fields.date`, not an unhandled error after verification.
- A slot document with a daypart that does not exist is an unusable answer (`503`) instead of a public availability
  answer that names it.
- An error entry in a Firestore `runQuery` answer (also after valid rows) is a provider error, so a partial answer never
  counts as free dayparts (the fix is in `Scpp.Shared.Firestore`).

### Changed

- `POST /bookings` requires `submissionId`, a lowercase UUID (`400` otherwise).
- `POST /bookings` answers `201` with `Location: /bookings/{id}` and `data { id, status }`, not `200` with an empty
  envelope. A retry with the same `submissionId` stores nothing twice and mails the rental team only when the first mail
  was not accepted.
- CORS allows `GET` as well as `POST`.
- Built on api-hosting 0.0.3 and the new Firestore library 0.0.1.

## [1.0.4] - 2026-12-06

### Fixed

- Publish the booking API under a new image tag because CI already published `1.0.3` in a main run that failed after pushing its images.

## [1.0.3] - 2026-12-06

### Fixed

- Publish the booking API under a new image tag because CI already published `1.0.2`.

## [1.0.2] - 2026-12-06

### Changed

- Rebuild with `Scpp.Shared.Api.Hosting` 0.0.2: the last spans are sent when the host stops. Behaviour
  and contracts are unchanged.

## [1.0.1] - 2026-12-06

### Changed

- Rebuild with `Scpp.Shared.Gmail` 0.0.2.

## [1.0.0] - 2026-12-06

### Changed

- Internal: the Gmail sending code (OAuth token cache, sending, address check, message encoding) moved to
  the shared `Scpp.Shared.Gmail` library, which the access API now uses as well. The mail that is sent,
  the log messages and the `503` on a delivery failure are unchanged. A subject too long for one encoded
  word (RFC 2047) is now folded over several lines; today's subjects are short, so the mail does not change.

## [0.0.9] - 2026-12-06

### Added

- Every request has a W3C trace id, sent as the `X-Trace-Id` response header (exposed through CORS)
  and as `trace.traceId` in the body. Traces of incoming requests and outgoing HTTP calls are
  exported to Google Cloud Trace when `Telemetry:Enabled` and `Telemetry:ProjectId` are set; the
  console log shows `TraceId` and `SpanId`.
- Every response, including errors, uses the shared envelope `{ "data", "error", "trace" }` from
  `Scpp.Shared.Api.Hosting`.

### Changed

- **Breaking:** `POST /bookings` answers `200` with an empty envelope instead of `204`. Problems are no
  longer `application/problem+json`: `400` is `validation-failed` with `error.fields`, a rejected
  verification is `403` `verification-failed`, and an unavailable verification or failed email is
  `503` `unavailable`.
- Logging setup moved to `Scpp.Shared.Api.Hosting`; the output is otherwise unchanged.

## [0.0.8] - 2026-12-05

### Changed

- Rebuild with the root solution, which now also contains the access API. No behaviour change.

## [0.0.7] - 2026-11-21

### Changed

- Add the SonarAnalyzer and CSharpGuidelines analyzers, treat Release warnings as
  errors, and enforce C# style analysis (braces, unused imports).
- Refactor validation and Gmail delivery code and bind the booking endpoint through
  dependency injection. Request and response behavior is unchanged.
- Release the changes above, which were merged after 0.0.6 but never published
  because the image publish step failed on the unchanged 0.0.6 tag.

## [0.0.6] - 2026-11-14

### Added

- Send validated, Turnstile-verified booking requests from `noreply@scpp.nl` to
  `verhuur@scpp.nl` through Gmail API OAuth, with the applicant in Reply-To.
- Cache and refresh access tokens, enforce an email deadline, and return `503`
  without a successful receipt when delivery is unavailable.
- Add Secret Manager runtime configuration and staged production form activation
  through the public `BOOKING_API_BASE_URL` build setting.

## [0.0.3] - 2026-11-12

### Added

- Require booking Turnstile tokens with server-side action and hostname checks,
  startup configuration validation, and token-free receipt logging.

## [0.0.2] - 2026-11-12

### Changed

- Move the booking endpoint from `POST /api/bookings` to `POST /bookings`. The old route is no longer available.

## [0.0.1] - 2026-11-12

### Added

- Established application versioning and a changelog.
