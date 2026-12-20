# Reservation WebKeys: decisions of 2026-12-20

Status: decided, implemented in booking API 1.3.4 and off until switched on (see `infra/README.md`). Bold facts come from <https://apidoc.boldsmartlock.com/>.

## 1. A failed WebKey goes to a manager

The booking API tries to create the WebKey, and mail it to the renter, once, in the request that completes the
reservation. If that fails for any reason, including running out of time, the key is marked `failed` and a manager
handles the rental by hand. The same goes for revoking after a cancellation or an edit: a failure is marked failed and
left to a manager.

There is no scheduled recovery job. Remove the `booking-web-keys` Cloud Run job, its scheduler and `--process-web-keys`.

## 2. Renters have no Bold account

Renters are not Bold users, and Bold requires a user to receive each share. Each reservation therefore gets a temporary Bold
user, named after the renter, which Bold removes by itself, and the share goes to that user. The user has only a name: no
e-mail address, phone number or invitation. The renter gets only the WebKey link.

## 3. No gaps between dayparts

A reservation's dayparts must be consecutive: morning and evening without the afternoon is not allowed. Each WebKey is
therefore one unbroken window, which a single Bold share can express.

## 4. 30 seconds for the whole booking call

A booking call answers within 30 seconds, WebKey work included. When time runs out, the reservation change stays saved,
the key is `failed` (see 1), and the call answers normally.

## 5. Doors and links

- A reservation of one building gets a share on that building's front door (devices `162489` and `162680`). A
  reservation of both buildings gets a share on the device group with both front doors (`18913`).
- The production host of WebKey links is not documented. The API accepts any `https://*.boldsmartlock.com` link.

## To confirm in the switch-on test

- That deleting a share makes its link stop working.
