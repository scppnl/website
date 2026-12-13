# Contact API

The .NET 10 minimal API validates requests from both frontends, verifies Turnstile,
and sends a Gmail notification. Foundation requests go from `noreply@blokhutdewildert.nl` to
`bestuur@blokhutdewildert.nl`; association requests go from `noreply@scpp.nl` to `info@scpp.nl`. The visitor's validated
email is Reply-To. HTTP 200 means Gmail accepted the notification, not guaranteed
inbox delivery. No visitor confirmation email is sent.

The normalized receipt log retains submitted contact fields; tokens and credentials
are excluded. Serilog uses Microsoft `ILogger<T>` and logs request completion.

## Structure

The component uses separate .NET projects with these responsibilities:

| Project | Responsibility | Project dependencies |
| --- | --- | --- |
| `Scpp.Shared.Contact.Api` | HTTP endpoints, validation, submission orchestration, result models, service interfaces, JSON serialization and host configuration | Domain, Infrastructure, Models |
| `Scpp.Shared.Contact.Models` | Public `ContactRequest` JSON contract | None |
| `Scpp.Shared.Contact.Domain` | Immutable normalized `ContactSubmission` model | None |
| `Scpp.Shared.Contact.Infrastructure` | Turnstile verification, Gmail delivery and structured receipt logging | Domain |

Within the API, `Endpoints`, `Serialization` and `Configuration` separate HTTP
handling from host configuration. The API also owns `Interfaces`, `Services`,
`Models`, `Validation` and `Verification`; Domain owns submission `Models`, and
Infrastructure owns `Email`, `Logging`, `Verification` and provider JSON `Serialization`.
All projects live under `src/` and belong to both the component and repository solutions.

`ContactApi.Build` is the composition root. It registers scoped
`IContactSubmissionService` and `IContactSubmissionSink` implementations.
The endpoint passes the request, trace identifier and request cancellation token
to the submission service. Validation produces either field errors or a normalized
domain submission. The submission service verifies valid requests through
`IContactVerificationService`; only accepted submissions reach the sink. The endpoint
maps validation errors to `400`, rejected verification to `403`, unavailable
verification to `503`, and returns `200` with an empty envelope only after Gmail accepts the message. Expected delivery failures
return `503` `unavailable` without a receipt log; unexpected failures propagate
to server error handling. The API sink sends through Infrastructure and then logs
one normalized receipt. `ContactSubmissionResult.Delivered` carries delivery success.
The API's service adapters connect its interfaces to concrete Infrastructure
implementations. Infrastructure references Domain only and never references the API.

Submission events use the logger category
`Scpp.Shared.Contact.Infrastructure.Logging.LoggingContactSubmissionSink`.
The message template and named properties retain the established submission log
contract. Serilog configuration and request completion logging stay in the API host;
the sink uses Microsoft `ILogger<T>`. Verification debug events use
`Scpp.Shared.Contact.Infrastructure.Verification.TurnstileVerifier`. Tokens stay in
the request contract and verification flow and are excluded from the domain submission
and submission logs. Turnstile settings validation remains in the API configuration.

## Local development

From the repository root, with the SDK selected by `global.json`:

```sh
DOTNET_ENVIRONMENT=Development dotnet run --project src/shared/contact-api/src/Scpp.Shared.Contact.Api -- --urls http://localhost:5081
```

The API now requires Turnstile settings at startup, including in Development.
Create a separate development widget (see below), then configure its secret through
your local secret manager or environment as `CONTACT_TURNSTILE_SECRET_KEY`. Set
`Turnstile__AllowedHostnames__0=localhost` and optionally index `1` to `127.0.0.1`.
Do not put real secrets in committed appsettings or shell command arguments.
Email settings are also required in Development: configure `ContactEmail__FoundationFrom`,
`ContactEmail__AssociationFrom`, `ContactEmail__FoundationTo`, `ContactEmail__AssociationTo`, and
`CONTACT_GMAIL_OAUTH_JSON` through a local secret manager/environment, using a
separate authorized test mailbox and test recipients. Tests stub Google services.

Development CORS permits `http://localhost` on ports 4173, 4200, 8787 and 8788.
Start either frontend with its `npm start`; the development build connects to
`http://localhost:5081`. For a static Wrangler preview against this API, first
build with `npm run build -- --configuration development`, then run
`npx wrangler dev --port 8787` (association) or `--port 8788` (foundation).
Do not use the `preview` script for this: it rebuilds the production configuration.

```sh
curl -i http://localhost:5081/contact \
  -H 'Content-Type: application/json' \
  -d '{"source":"association","name":"Jan","email":"jan@example.nl","childName":"Piet","message":"Kunnen we kennismaken?","turnstileToken":"<fresh-token>"}'
curl -i http://localhost:5081/contact \
  -H 'Content-Type: application/json' \
  -d '{"source":"foundation","name":"Jan","email":"jan@example.nl","phone":"","subject":"viewing","message":"Kunnen we het clubhuis bekijken?","turnstileToken":"<fresh-token>"}'
```

## Contract

`GET /` returns the existing plain-text identity. `POST /contact` accepts JSON:

| Field | Validation |
| --- | --- |
| `turnstileToken` | Required, nonblank, at most 2,048 characters; obtain a fresh token from the widget for each attempt |
| `source` | Required: `association` or `foundation` |
| `name` | Required, at most 200 characters |
| `email` | Required email address, at most 254 characters |
| `message` | Required, at most 10,000 characters |
| `childName` | Optional association form field, at most 200 characters |
| `phone` | Optional foundation form field, at most 50 characters |
| `subject` | Required for foundation: `question`, `viewing`, `other`; omitted for association |

Surrounding whitespace is trimmed before validation, email delivery and logging. Whitespace-only
required fields are rejected; blank optional fields become null. Internal message
formatting is preserved. After field validation, the API calls `https://challenges.cloudflare.com/turnstile/v0/siteverify`.
It requires `success: true`, action `contact`, and an exact configured frontend
hostname match before accepting the request. After Gmail accepts the notification, requests produce one structured log entry with
all contact fields (excluding the verification token), UTC timestamp and the W3C trace identifier (the same value as `trace.traceId` and `X-Trace-Id`), then return `200` with an
empty envelope `{ "data": null, "error": null, "trace": { "traceId": "…" } }`.
Invalid fields return `400` `validation-failed` with `error.fields`, keyed by camelCase field names. Malformed JSON returns `400`; unsupported content
types return `415`. Failed verification (including wrong hostname/action or expired/reused tokens)
returns `403` `verification-failed`. Verification network failures, timeouts
(10 seconds), non-success HTTP responses, and malformed responses return `503`.
Verification does not automatically retry. Rejected request bodies and verification
tokens are not logged. Verification outcome categories are available at Debug level
in the contact handler logs. Cancellation propagates to the verification request.

## Production configuration

The production API runs on Cloud Run at
`https://contact-api-979979719406.europe-west4.run.app`; `GET /` returns HTTP 200
with `Contact API`, and the submission endpoint is `POST /contact`.
Both frontends use injectable `CONTACT_API_BASE_URL`, defaulting to their Angular
environment's `contactApiBaseUrl`. The build wrapper injects the public repository
Actions variable `CONTACT_API_BASE_URL` into both production bundles. Set it to
`https://contact-api-979979719406.europe-west4.run.app`, without `/contact`.
Once `api.blokhutdewildert.nl` is live, use `https://api.blokhutdewildert.nl` instead: the
[API gateway](../../foundation/api-gateway/README.md) Worker forwards `/contact` to this service.
The association `/contact` form submits `source: association`; the foundation
`/contact` form submits `source: foundation`. The server chooses the recipient.
Development replacements retain `http://localhost:5081`.

An empty URL or site key disables submission with an unavailable notice. Invalid
nonempty API URLs fail the build; use an HTTPS origin with no path or credentials.
Worker runtime variables cannot configure these static Angular assets. Nx's build
inputs include the URL. No requests are sent during prerendering or hydration.
Foundation `/reserveren` continues using the separate booking API and rental mailbox.

The API's default CORS allowlist is empty. Set `Cors:AllowedOrigins` through
configuration, for example these environment variables when starting the hosted API:

```sh
Cors__AllowedOrigins__0=https://scpp-association.de-wildert-penp.workers.dev
Cors__AllowedOrigins__1=https://scpp-foundation.de-wildert-penp.workers.dev
```

CORS permits JSON POST preflights for configured origins without credentials.
Update the allowlist when custom frontend domains are added. It is a browser
access policy, not authentication of the client-provided `source` field.

## Verification

```sh
npm run nx -- run contact-api:test
npm run nx -- run-many -t test -p frontpage-association frontpage-foundation
dotnet publish src/shared/contact-api/src/Scpp.Shared.Contact.Api -c Release -r linux-x64 --self-contained -o artifacts/publish/contact-api
```

Publishing requires the platform's native compiler and zlib development libraries.
HTTP tests start a local Kestrel server to verify actual binding, status codes,
envelope serialization, logging and CORS. Frontend tests cover request
mapping, validation, pending state, successful reset, failure/retry and an absent
API URL. Service tests verify validation and submission orchestration without
starting a web host. Delivery tests cover fixed routing, MIME encoding, safe headers, cached OAuth refresh,
provider failures, cancellation, and receipt timing behind `IContactSubmissionSink`.

## Turnstile: GitHub and Cloudflare deployment setup

CI builds the native container and publishes affected images on pushes to `main`;
manual CI runs on `main` publish both APIs. The contact image is
`scppnl/contact-api:<Version>`, using the API `.csproj` version. Existing tags
require a version bump. Repository variable `DOCKER_HUB_USER` must be `scppnl`,
and repository secret `DOCKER_HUB_KEY` must permit pushes. See the root
[Docker Hub publication instructions](../../../README.md#publish-api-images-to-docker-hub)
for setup and retry behavior. CI deploys the verified digest to the existing
`contact-api` Cloud Run service through the Artifact Registry `dockerhub` mirror,
then smoke-checks `GET /`. Only main pushes and manual main runs deploy; no API
selection skips deployment. Verified partial publication successes still deploy
while the workflow remains failed; any selected tag already pushed needs a
`.csproj` version bump before repeating publication.

See [Cloud Run deployments](../../../README.md#cloud-run-api-deployments) for the
service/revision/digest/commit outcome summary, independent failures, deployment
retries and rollback to a retained revision. Frontend URL activation is described below.

### 1. Create the production Cloudflare widget

In the existing **De Wildert PenP** Cloudflare account, open **Turnstile → Add
widget**, name it `scpp-contact-production`, select **Managed**, and leave
pre-clearance disabled. Register these hostnames (no scheme, port or path):

- `scpp-association.de-wildert-penp.workers.dev`
- `scpp-foundation.de-wildert-penp.workers.dev`
- `scpp.nl`
- `blokhutdewildert.nl`

Use this widget for both forms, with action `contact`. Turnstile domain settings
alone do not configure DNS or Worker custom domains. The backend allowlist below
accepts only these exact hostnames, even where Turnstile permits subdomains.
If a `www` hostname will serve a form, explicitly add it to the backend and CORS
configuration too. Do not allow localhost on the production widget/backend.

### 2. Configure GitHub Actions

In **Repository → Settings → Secrets and variables → Actions → Secrets → New
repository secret**, keep the contact widget site key:

| GitHub repository secret | Cloudflare value | Destination |
| --- | --- | --- |
| `CONTACT_TURNSTILE_SITE_KEY` | Site key | Frontend build; public in browser assets |

The build/check job on `main` maps `CONTACT_TURNSTILE_SITE_KEY` to the frontend
build environment variable `TURNSTILE_SITE_KEY`. Add the site-key secret before
merging; PR checks use dummy keys, but production frontend builds require a real key.

The contact verification secret is already stored as
`contact-turnstile-secret-key:latest` in Google Secret Manager and attached to
Cloud Run as `CONTACT_TURNSTILE_SECRET_KEY`. No GitHub repository secret with
that name is needed. CI never reads the runtime secret.

Keep the existing `production` environment configuration:

- Variable `CLOUDFLARE_ACCOUNT_ID` for the existing account.
- Secret `CLOUDFLARE_API_TOKEN` with deployment access to the two existing Workers.
- Variable `GCP_WORKLOAD_IDENTITY_PROVIDER` set to `projects/979979719406/locations/global/workloadIdentityPools/github/providers/scppnl-website`.
- Variable `GCP_SERVICE_ACCOUNT` set to `github-deployer@websites-514515.iam.gserviceaccount.com`.

The API job uses keyless Workload Identity Federation in this main-only
production environment. No Google credential secret is required.

No Turnstile-management permission is needed on the deployment API token because
the widget is created in the dashboard. Never put the widget's **secret key** in
frontend builds, GitHub artifacts, or the static frontend Workers.

Production frontend builds fail if the site key is missing or a Cloudflare test
key. PR/non-main CI builds use a dummy site key and mocks, without production
secrets. Changing the GitHub secret does not trigger a build: run **Actions → CI →
Run workflow → main** to rebuild and deploy both frontends. This also publishes
and deploys both APIs, so bump any already-published selected API versions first.
Nx's frontend build inputs include the site key and release-validation flag to
avoid stale cached builds.

### 3. Existing Google Cloud runtime configuration

The Cloud Run service already attaches the Secret Manager secret as runtime
variable `CONTACT_TURNSTILE_SECRET_KEY` and stores the hostname and CORS values
below. Runtime configuration is managed by Terraform and carried over to new
image revisions. CI updates only the image and does not set or clear these values,
secret attachments, service account, scaling or ingress.

```text
Turnstile__AllowedHostnames__0=scpp-association.de-wildert-penp.workers.dev
Turnstile__AllowedHostnames__1=scpp-foundation.de-wildert-penp.workers.dev
Turnstile__AllowedHostnames__2=scpp.nl
Turnstile__AllowedHostnames__3=blokhutdewildert.nl
Cors__AllowedOrigins__0=https://scpp-association.de-wildert-penp.workers.dev
Cors__AllowedOrigins__1=https://scpp-foundation.de-wildert-penp.workers.dev
Cors__AllowedOrigins__2=https://scpp.nl
Cors__AllowedOrigins__3=https://blokhutdewildert.nl
```

The secret/hostname list must be present at startup; official test secrets and
loopback hostnames are rejected outside Development. Allow outbound HTTPS to
`challenges.cloudflare.com:443` and expose the API over HTTPS. The API deliberately
omits optional `remoteip` until the host's proxy trust model is configured.

### 4. Enable the frontends and verify

Set the **repository Actions variable** `CONTACT_API_BASE_URL` to
`https://contact-api-979979719406.europe-west4.run.app` only after the email-enabled
API is deployed and delivery verified. Both sites use the same API origin and their
own fixed source values. Keep `CONTACT_TURNSTILE_SITE_KEY` configured as above.

Run **CI → Run workflow → main**, with **sites_only** enabled, to rebuild and deploy
both sites without API image publication or version bumps:

```powershell
gh workflow run ci.yml --repo=scppnl/website --ref=main -f sites_only=true
```

Variable changes do not trigger a build. On each deployed `/contact` page, submit
with a fresh real widget token: confirm HTTP 200, one receipt log, correct destination,
and Reply-To. Invalid/missing/expired tokens produce no email or receipt. Verify
fresh-token retry after error. Turnstile replay detection is eventually consistent,
not application-level exactly-once processing.

### Development and automated tests

Create a separate Managed widget permitting `localhost` and `127.0.0.1`. Set its
site key as `TURNSTILE_SITE_KEY` in the frontend development process and its secret
only in the Development API environment. Run the frontend with `npm start`;
the wrapper also accepts normal Angular serve arguments. Development builds and
local production builds accept an absent site key and then disable submission.
Set `REQUIRE_TURNSTILE_SITE_KEY=true` locally to exercise release validation.

Unit/HTTP tests mock the SDK and Siteverify transport; they enforce hostname and
action checks without contacting Cloudflare. Official dummy keys can test the UI
but cannot pass this backend's strict checks unchanged: dummy Siteverify success
returns hostname `example.com` and no action. Do not weaken those checks to make
dummy tokens work. Use real development keys for end-to-end verification.

References: [server verification](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/),
[widget lifecycle](https://developers.cloudflare.com/turnstile/get-started/client-side-rendering/),
[testing](https://developers.cloudflare.com/turnstile/troubleshooting/testing/).

## Gmail configuration and rollout

Sending goes through the shared [Gmail library](../gmail/README.md), which holds the OAuth token
cache, the send call and the message encoding; this API builds the text and logs the outcome.

Terraform already manages `contact-gmail-oauth`, its attachment as
`CONTACT_GMAIL_OAUTH_JSON`, and secret-specific accessor access for
`contact-api-runtime@websites-514515.iam.gserviceaccount.com`. It also configures:

```text
ContactEmail__FoundationFrom=noreply@blokhutdewildert.nl
ContactEmail__AssociationFrom=noreply@scpp.nl
ContactEmail__FoundationTo=bestuur@blokhutdewildert.nl
ContactEmail__AssociationTo=info@scpp.nl
```

The earlier single `ContactEmail__From` is no longer read: the host does not start without both `*From` settings, so apply
Terraform before deploying the image.

There is one credential, authorized as `noreply@scpp.nl`. Gmail sends as the authorized mailbox, so
`noreply@blokhutdewildert.nl` must be a verified "Send mail as" alias of it (Gmail settings, Accounts). Without the alias
Gmail does not fail: it sends foundation mails from `noreply@scpp.nl`. Always check the From header of a received mail.

Startup validates all four mailbox settings and the JSON fields `client_id`,
`client_secret`, and `refresh_token`. It does not test credentials against Google.
No credential value belongs in GitHub Actions, images or Terraform state.

1. Confirm the existing `noreply@scpp.nl` Gmail-enabled Workspace mailbox and that
   `bestuur@blokhutdewildert.nl` and `info@scpp.nl` accept messages, including group restrictions.
   Check existing Google SPF, DKIM and DMARC configuration.
2. Verify an enabled version of `contact-gmail-oauth` exists. If replacement is
   needed, create a separate contact Web OAuth client in the existing Internal
   **De Wildert / P&P APIs** app. Use the
   [booking Gmail-only consent procedure](../../foundation/booking-api/README.md#workspace-and-oauth-setup-administrator-once),
   authorizing `noreply@scpp.nl` with only `https://www.googleapis.com/auth/gmail.send`.
   Upload its protected credential JSON directly to Secret Manager with the
   operator's account; mailbox authorization must not use gcloud ADC.
3. Apply recipient/runtime configuration through the infrastructure workflow,
   inspect its Terraform plan, and deploy the email-enabled contact image through CI.
   Cloud Run needs an enabled secret version before starting a revision. Allow
   outbound HTTPS to `oauth2.googleapis.com` and `gmail.googleapis.com`.
4. From a frontend running on an allowed CORS/Turnstile hostname and configured to
   use the deployed API, verify one controlled foundation request arrives only in
   `bestuur@blokhutdewildert.nl`, from `noreply@blokhutdewildert.nl`, and one association request only in
   `info@scpp.nl`, from `noreply@scpp.nl`. Check the From header, content, accents and Reply-To.
5. Enable both production contact pages with `CONTACT_API_BASE_URL` and a websites-only
   rebuild as above. No additional GitHub email credential secret is needed.

Email authentication and sending share a 15-second deadline, after Turnstile's
10-second deadline. Caller cancellation stops work before sending; after submission
starts, the bounded send and receipt recording finish even if the visitor disconnects.
There is no durable queue, automatic send retry, or deduplication. A timeout after
Gmail acceptance can cause a duplicate when the visitor retries.

Provider failures return generic HTTP 503. Forms keep their values and require a
fresh Turnstile token. Monitor Cloud Run request failures and `Contact email unavailable`
warning categories. Provider bodies and credentials are never logged. Gmail 401
invalidates only the rejected cached token; the next submission refreshes it.
To rotate credentials, upload a new secret version and deploy a new revision so
instances read `latest`. Verify delivery before retiring superseded grants.
For persistent failures, clear `CONTACT_API_BASE_URL` and run `sites_only=true`
to disable the forms while repairing the service. `GET /` remains a non-sending
identity check and does not prove email delivery is working.
