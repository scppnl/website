# Stichting Blokhut De Wildert

Angular 22 with prerendered HTML and client hydration. Cloudflare Workers Static
Assets serves this site; Angular's server bootstrap runs only during the build.
There is no deployed JavaScript Worker or Express server.

## Development and validation

Use Node 24.22.1 (`nvm use` at the repository root; minimum 24.15) and npm 11.19.1.
From `src/apps/frontpage-foundation`:

```sh
npm ci
npm start
npm run build
npm run check:hosting
npm run preview -- --port 8788
```

`npm start` runs Angular's development server. `preview` builds, checks and serves the assets
through local Wrangler at `http://localhost:8788`; restart it after source changes.
`check:hosting` verifies every prerendered route, hydration markers, the root
`404.html`, Wrangler's static-only settings, and Workers Free asset limits.
`npm test -- --watch=false` runs the foundation unit tests.
The repository Nx `test` target builds first and includes these hosting checks.

## Cloudflare deployment

The committed `wrangler.json` names this Worker **`scpp-foundation`** and publishes only
`dist/frontpage-foundation/browser/`. The other site has its own Worker, build directory and deployment;
neither deployment overwrites the other. Both apps pin the same Wrangler release.

```sh
npx wrangler login
npm run build
npm run check:hosting
npx wrangler deploy --dry-run
npm run deploy
```

`deploy` rebuilds and checks the site before uploading. Authenticate with your own
Cloudflare account using Wrangler login or a scoped `CLOUDFLARE_API_TOKEN` in CI;
keep tokens out of the repository. GitHub Actions publishes affected websites
after checks pass on `main`; see the [repository deployment guide](../../../README.md#production-deployments)
for credentials, manual redeployment, verification and rollback.
The initial deployment can use its `workers.dev` address. To attach a production
hostname, add a **Custom Domain** to this Worker in the Cloudflare dashboard, or
commit the intended custom-domain `routes` configuration after confirming the
zone and hostname. Use a different domain for each site. Angular does not need a
hostname allowlist for prerendered static hosting.

The build preserves the Nx output location. Routes `/`, `/gebouw`, `/ligging`, `/tarieven`, `/reserveren`, `/contact`, `/inloggen`, `/inloggen/geen-toegang`, `/toegang-aanvragen`, `/beheer/toegangsaanvragen`, `/beheer/toegangsbeleid`, `/beheer/reserveringen` each have real HTML.
The `404` Angular route is copied to root `404.html` for Workers' `404-page`
handling, so unknown direct URLs return HTTP 404 with the site's own content.
Client navigation also renders the not-found component. `drop-trailing-slash`
redirects route URLs to the version without a trailing slash. Footer years
use the prerendered value during hydration and refresh to the visitor's local
date after hydration, so old builds remain current without a mismatch.
Static asset requests are free and unlimited on Workers, with no Worker CPU
execution here. The Free plan permits 20,000 files per deployment and 25 MiB per
file; `check:hosting` enforces those limits. See [Workers Static Assets](https://developers.cloudflare.com/workers/static-assets/)
and [limits](https://developers.cloudflare.com/workers/platform/limits/#static-assets).

## Forms

The contact form validates inputs and posts through `ContactMessageService` to the
shared contact API. At `/contact`, requests use `source: foundation` and are emailed
from `noreply@scpp.nl` to `bestuur@blokhutdewildert.nl`, with the visitor as Reply-To.
The UI confirms success after Gmail accepts the message. Development builds use
`http://localhost:5081`. Set repository Actions variable `CONTACT_API_BASE_URL` to
`https://contact-api-979979719406.europe-west4.run.app` after verifying delivery,
then run CI on `main` with `sites_only=true` to rebuild both sites. Empty URL or
Turnstile configuration disables submission; failure retains input for a fresh-token retry. See the
[contact API guide](../../shared/contact-api/README.md) for startup and configuration.

The booking form posts to the .NET booking API and retains its existing validation,
success, and error presentation. Run the API in Development on port 5080 (see the
[booking API guide](../../foundation/booking-api/README.md)) alongside `npm start`.
The development build uses `http://localhost:5080`; the API allows the development
frontend origin `http://localhost:4200`.

Before a production build, set `BOOKING_API_BASE_URL` in the process environment
(repository Actions variable in CI) to the separately hosted API origin and configure
that API's `Cors:AllowedOrigins` with the frontend origin. An empty URL, the default
in production, rejects submission without sending a request. This configuration is
compiled into the static assets; changing it requires a rebuild.
Use **CI → Run workflow → main → sites_only** to rebuild/deploy the websites
without publishing API images or bumping API versions. The CLI equivalent is
`gh workflow run ci.yml --repo=scppnl/website --ref=main -f sites_only=true`.

The API validates and verifies requests, emails the rental team, and then logs a
receipt. HTTP 200 triggers the existing success state only after Gmail accepts the
notification. Email failures return 503, preserve entered values, and require a fresh
Turnstile token. A booking is still a request awaiting confirmation. Follow the
[Gmail rollout guide](../../foundation/booking-api/README.md#gmail-configuration-and-rollout)
and verify real delivery before setting the production URL. Clear the variable and
rebuild to disable submissions if email delivery fails persistently.

## Toegangsaanvragen

`/toegang-aanvragen` is a form for asking the board (bestuur) for access to the building locks:
the locks, a period and a reason. The page is `noindex` and not linked from the menu or footer,
and it sits outside the site layout like `/inloggen`. Only signed-in visitors reach it
(`requireSession`).
Submitting calls `POST /access/requests` of the [access API](../../foundation/access-api/README.md)
through `HttpLockAccessRequestService`, which the route provides for `LockAccessRequestService`.
The API sits behind the gateway, which never sees the host-only session cookie, so
`AccessTokenService` first trades the session for a short-lived bearer token (`POST /auth/token`
of the auth API, with credentials) and `accessTokenInterceptor` adds it to requests to
`ACCESS_API_BASE_URL` and to nobody else. The token is kept in memory only. The request holds no
requester: the API takes the signed-in user from the token. A `401` that survives one retry with a
fresh token shows "je bent niet meer ingelogd", keeps the form filled and links to a sign-in in a
new tab.
Set the repository Actions variable `ACCESS_API_BASE_URL` to the gateway origin
(`https://api.blokhutdewildert.nl`, HTTPS, no path) only after the access API 0.0.2 is deployed
and verified; local development uses `http://localhost:5083`. While it is empty, sending fails
and the form says so.
Periods are clubhouse time (`Europe/Amsterdam`) whatever the browser's time zone: the past-start
check, the summary and the confirmation use that zone, and the request sends the matching UTC
instants (`2026-12-28T16:00:00.000Z`).

### The list and an opened item

`/beheer/toegangsaanvragen` and `/beheer/reserveringen` show either their list or one item, at every width, and only the
page scrolls. The list is a table with a "Let op" column, and cards below 64rem; the whole row is the link to the item, and
the status is shown per row only in the *Alle* tab. An opened item has its facts on the left and what can be done with it on
the right (below them when they do not fit), a link back to the list, and "1 van 4 openstaand" with arrows to the item before
and after it in the current tab, search and lock filter. The arrows replace the address, so Back returns to the list, which
gets its scroll position back and focuses the row it was left from (`list-detail-scroll.ts`, `shared/list-navigation.ts`,
`shared/item-pager/`).

### A link to one request

Each request has its own address: `/beheer/toegangsaanvragen/{id}`. The board's e-mail about a new request links to it,
and "Link kopiëren" in the details of a request copies it for another manager. The list and the requests are one route
(`AccessRequests` with an empty and an `:aanvraag` child), so moving from one request to another keeps the page, the
filters and the messages. The details list the other open requests of the same person, with the overlaps of each; the form
has the box that applies the decision to them. A decided request still lists what the person has open, unless its
decision is being changed. Opening a link switches to the status tab the request has; an id that is not in the list shows
"Aanvraag niet gevonden" with a link to the list. Older `?aanvraag={id}` links are sent on to the new address.

The host has no page for such an address: `public/_redirects` answers `/beheer/toegangsaanvragen/*` with the
prerendered list page (status 200, no redirect), the route is not prerendered (`app.routes.server.ts`) and
`npm run check:hosting` checks the rule is in the build. Signing in leads back to the request: `/inloggen?return=` also
accepts `/beheer/toegangsaanvragen/` and an id (exactly 20 letters and digits), which the auth API has to accept as
well (auth API 1.0.6 and later; before that the visitor lands on the default page).

### A link to one reservation, and the conflict warnings

Each reservation has its own address too: `/beheer/reserveringen/{id}`, built like the one for requests (`Reservations` with an
empty, a `nieuw` and a `:reservering` child; opening or closing a reservation changes the address, and the browser's back
button works).
Opening a link switches to the status tab the reservation has; an unknown id shows "Reservering niet gevonden". The host
answers `/beheer/reserveringen/*` with the prerendered list page (`public/_redirects`, `app.routes.server.ts`, and
`npm run check:hosting` checks the rule). Signing in leads back to the reservation: `/inloggen?return=` carries the address when
it is `/beheer/reserveringen/` and a lowercase UUID, and so does the "log opnieuw in" link of the page while a reservation is open.
From `/beheer/reserveringen/nieuw` signing in leads to the list: the auth API does not know that address. The auth API accepts that address from 1.1.2 on (`AuthSettings.ReservationReturnPrefix`;
`eng/return-pages.test.mjs` checks the prefix and the id shape against the site's `RESERVATION_RETURN_PREFIX`). With an older auth API,
a visitor who had to sign in lands on `Auth:PostSignInPath` (the home page by default).

Both pages warn when access and a rental overlap, so the board and the rental team see it from either side. Nothing is
changed by it. On a request, the access API's `reservedPeriods` show as "Clubhuis verhuurd" in the list and in the details,
each period with a link to its reservation(s) for someone with `bookings.manage` (`bookingIds`). On a reservation, the
booking API's `accessConflicts` show as "Toegang aangevraagd" in the list and in the details, each with its status and, for
someone with `access-requests.manage`, a link to the request. When the API says it could not check
(`reservedPeriodsUnavailable`, `accessConflictsUnavailable`) the details say so quietly: a failed check is never shown as
"no conflicts". Works with access API 1.1.0 and booking API 1.2.0 and later.

### Reservations

`/beheer/reserveringen` is for the rental team (the permission `bookings.manage`, see the
[booking API](../../foundation/booking-api/README.md#managing-reservations)). The admin menu links *Toegangsaanvragen*
and *Reserveringen*, each only for people with that permission, and `/beheer` itself sends a visitor to the first page
they may use (`managementLanding`: the access requests, then the reservations). A hard load of the prerendered `/beheer`
page still redirects to the access requests, which say when the account has no access there. This only hides links: the
APIs enforce access.

The page lists all reservations (`GET /bookings`) with a tab and a count per status (Aangevraagd, Goedgekeurd, Afgerond,
Afgewezen, Geannuleerd, Alle). An opened reservation shows the renter, the rental, the history and what the status allows
(`reservations/reservation-rules.ts`, the same moves as the API): approve, reject or cancel a request; complete or cancel
an approved reservation; cancel a completed one. A request has its form open at once, with *Goedkeuren* and *Afwijzen*
(neither chosen) and "Besluit opslaan"; *Reservering annuleren* and the steps of an approved or completed reservation open
their own form. A change has a comment (at most 1,000 characters) and a checkbox to mail
the renter, which is ticked by default; the mail is the API's Dutch text per status. After saving, the banner has
*Ongedaan maken*, which saves the previous status at once (`PUT /bookings/{id}/status`) on the revision the change
returned, without a mail. The details also offer to take the latest change back with the form (so a comment and a mail are
possible), and, when the API reports that the renter's mail was not accepted, to try that mail again (the same change
with *notify*). *Gegevens wijzigen* replaces all details (`PUT /bookings/{id}`); it is a state of the reservation's page,
without an address of its own. *Reservering toevoegen* opens `/beheer/reserveringen/nieuw` and adds a
reservation by hand (`POST /bookings`, starting as aangevraagd or goedgekeurd, no mail); the address of the new reservation
then replaces that of the form. An edit is a change to the revision the form was opened on, also when the list was read again
meanwhile (a save after somebody else's change is `412`, and what was typed is not sent over it). The add form makes one
`submissionId` and sends it again on a retry, so a save whose answer was lost adds one reservation; `409`
`submission-conflict` (the id belongs to a reservation with other details) starts the form over with a new id. After a
save the list keeps the order of the API (date, first daypart).

The calls are `HttpReservationService` (provided by the route for `ReservationService`). Every call opts in to the bearer
token with the `MANAGEMENT_REQUEST` context token of `accessTokenInterceptor`, which attaches it only below
`ACCESS_API_BASE_URL`, or below `BOOKING_API_BASE_URL` for a request that opted in: the booking form's public calls never
send a token. A change names the `revision` it saw in a quoted `If-Match`. The page says what the API answers: `409`
`slot-taken` names the dayparts another reservation holds (nothing is saved, the form stays), `412` and `428` (somebody
else changed it, the list is read again), `409` `transition-not-allowed`, `404`, `403`, `401` (a sign-in link for a new tab
keeps what was typed) and `503` (nothing could be confirmed, the list is read again). When the list cannot be read again
after a failure, changes wait until it can.

### Deciding and the e-mail

On `/beheer/toegangsaanvragen` a manager approves or rejects a request (`PUT .../decision`), and the
form's checkbox "Stuur {voornaam} een e-mail met het besluit en de toelichting" is ticked unless
the manager turns it off. It becomes the body's `notify`; the access API mails the requester after
the decision is stored, and answers with `notified` (see its
[E-mail section](../../foundation/access-api/README.md#e-mail)). A mail that fails does not fail
the decision. The message after saving uses the returned delivery state, including decisions that
were already mailed when the checkbox was off. For a series, it shows how many decisions were
mailed so the manager knows whether to tell the requester themselves.
The message after saving has a close button, and closes by itself when the open request changes (not for
a change of tab or filter). "Ongedaan maken" does not act at once: it opens the decision form, under "Besluit
terugdraaien", with the opposite of the decision just saved (the earlier explanation when a revision is taken
back, and the rest of the series). It is saved like any other decision, on the revision the decision left, and
the mail checkbox is ticked when the decision that is taken back was mailed. The page does not withdraw
decisions: undoing an approval of a new request records a rejection, and a mail that was sent stays sent.

An approval also gives the requester access to the locks in Bold, and rejecting or withdrawing it takes
that access away again (see the access API's [Bold section](../../foundation/access-api/README.md#bold-smart-locks)).
The page says what the API answers:

- **No Bold account with the requester's e-mail address** (or several), **a Bold account that changed since
  an earlier approval**, **a period in the repeated hour of the autumn clock change**, or **Bold cannot be
  reached**: the form shows a Dutch message and nothing was saved. The request form refuses such a time too.
- **Saved, but Bold is not in line yet**: the list is read again and the details show, per lock, whether
  the access "staat klaar", is "geen toegang" or "bijwerken mislukt", with "Opnieuw proberen"
  (`PUT .../lock-access`), also when a lock has no record yet. A decision is only mailed once the access
  stands. For a series, the message lists the requests that need another try next to those not saved.

### Toegangsbeleid

Managers with `access-requests.manage` can open **Toegangsbeleid** from the management
menu at `/beheer/toegangsbeleid`. Signing in from this page returns to it, which needs
auth API 1.1.5 or later.

Every category of the request form has its own rule. The access API stores and enforces
them (see its [Toegangsbeleid section](../../foundation/access-api/README.md#toegangsbeleid),
which needs access API 1.1.6 or later): a request inside every rule of an automatic category
is approved at once, a blocked category takes no requests, and everything else goes to a
manager. A category nobody has saved yet leaves every request to a manager.

The page reads all rules with `GET /access/policies` through `HttpAccessPolicyService`,
which the route provides for `AccessPolicyService` together with `AccessPolicyStore`.
Opening the page again reads the rules once more in the background: a category with a change or with a save under way
keeps what it has, including its revision. When that read fails, the page goes on with what it had.

Changes are only held in memory, per category, until **Opslaan** stores them
(`PUT /access/policies/{category}` with the revision in `If-Match`) or
**Wijzigingen ongedaan maken** drops them. They are kept while the manager looks at the
requests, and dropped on signing out, on a change of account and on losing the permission.
A category with a change is marked "Niet opgeslagen". When a colleague saved it first
(`412`), nothing is saved until the manager loads the stored rule, which drops the change of
that category only; the editor of the category is disabled until the answer is there.
A change is saved as the account that made it or not at all. The save names that account
(`EXPECTED_ACCOUNT`), and `accessTokenInterceptor` sends it only with a token of that account, also
when it repeats the request after a `401`. After signing in as somebody else in another tab,
nothing is sent, the changes are dropped and the page says so. Groups the API refuses are listed with the reason: they do not exist,
are not security groups, or cannot be read (the access API needs the Groups Reader role,
see [infra](../../../infra/README.md)). The page takes at most ten groups per category and a
monthly maximum of 1 to 999; an empty maximum can be saved and leaves the rule incomplete.

**Proefaanvraag** runs the rule as it is on screen, also before it is saved, on an example
request with a chosen group, previous approvals and rental overlap. It calls no API. The
start of the access period determines which calendar month's approvals to enter. The camp
example runs from Friday at 18:00 to Sunday at 12:00. Camp limits range from one to 96
hours in one-hour increments. Overnight approval requires explicit selection. Rental
overlap makes submission impossible regardless of the category's mode. The simulator and
the access API run the same cases (`policy-cases.json` in the access API's tests), so their
evaluators cannot drift apart.

The request form confirms an automatic approval at once. When not every lock is ready, it says
so and asks a member who needs the access soon to contact the board; it does not say that the
board was told, because nobody is when the period has already ended. A request that a manager
rejected while its locks were being shared is confirmed as rejected. The management page names the access policy as the one who approved such a
request; a manager can revise it like any other decision.

## Turnstile protection

Contact submissions require a current Turnstile token. Set the public site key
through the frontend process environment (`TURNSTILE_SITE_KEY`); CI reads it from
the GitHub repository secret `CONTACT_TURNSTILE_SITE_KEY`. Keep the hosted API origin in
`src/environments/environment.ts`. The `CONTACT_TURNSTILE_SECRET_KEY` verification
secret belongs only in the
.NET API runtime; it must never be supplied to the frontend build.

See the [contact API deployment/setup guide](../../shared/contact-api/README.md#turnstile-github-and-cloudflare-deployment-setup)
for Cloudflare widget creation, GitHub settings, the four production hostnames,
API runtime configuration, local development, and the deployment checklist.

Booking submissions use a separate widget with action `booking`. Set its public
key as `BOOKING_TURNSTILE_SITE_KEY` in the frontend process; CI reads the GitHub
repository secret with the same name. The matching `BOOKING_TURNSTILE_SECRET_KEY`
belongs only in the booking API runtime. Production foundation builds require
both contact and booking site keys. An absent booking URL or site key disables
submission while leaving the calculator usable. Verification resets after every
request and form values are preserved after failures.

See the [booking API setup guide](../../foundation/booking-api/README.md) for widget
creation, GitHub secrets, API configuration, development keys, and rollout order.
