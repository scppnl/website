# scppnl/website

The association and foundation Angular apps live in `src/apps/`. Each keeps its
own `package.json`, `package-lock.json`, scripts, and `node_modules`; the root npm
package contains only repository tooling. This is not an npm workspace.

## Local checks

Use Node 24.22.1 (`nvm use`; minimum 24.15) and npm 11.19.1:

```sh
npm install --global npm@11.19.1
npm ci
npm run ci:tooling
npm run ci:all
```

`ci:all` discovers every Nx project, clean-installs the registered npm apps using
their individual lockfiles, and runs build and test targets. Failures stop the
command and return a nonzero exit status. Nx may reuse its local task cache;
to force actual execution, set `NX_SKIP_NX_CACHE=true` when running the command.
Nx Cloud is disabled. GitHub caches npm downloads, not task results or build
artifacts.

For affected checks, fetch `origin/main` first and use:

```sh
git fetch origin main
npm run ci:projects
npm run ci
npm run ci -- --base=<ancestor-sha> --head=HEAD
npm run ci:projects -- --files=src/apps/frontpage-association/src/app.ts
```

Local selection defaults to the merge base of `HEAD` and `origin/main`. Explicit
`--base` and `--head` compare committed changes between those refs; the base must
be an ancestor. These modes do not include uncommitted changes. Supply repeatable
`--files=path` options to examine specific files, or use `--all`/`ci:all`.
Missing or unusable Git baselines select every project conservatively.

To install dependencies without running application targets, or use Nx directly:

```sh
npm run ci:install
npm run ci:install -- frontpage-association
npm run nx -- show projects
npm run nx -- run frontpage-association:test
npm run nx -- run frontpage-foundation:build
```

Direct Nx execution needs the relevant app dependencies installed first. Existing
commands inside either app still work. Both Angular apps prerender static HTML
and deploy to separate Cloudflare Workers Static Assets with matching pinned
Wrangler versions. Each `test` target depends on its build and runs
`check:hosting` for route content, hydration markers, 404 output, hosting settings,
and Free plan asset limits. Foundation unit tests also run once with watch mode
disabled. See the [association hosting guide](src/apps/frontpage-association/README.md)
and [foundation hosting guide](src/apps/frontpage-foundation/README.md) for local
Wrangler preview, dry runs, deployment, custom domains, and existing form stubs.

## Roslyn CodeLens MCP server

Claude Code (`.mcp.json`) and Codex (`.codex/config.toml`) start
[Roslyn CodeLens](https://github.com/MarcelRoozekrans/roslyn-codelens-mcp),
locally and in cloud sessions. It gives agents semantic C# tools such as finding
references, callers and implementations, and running diagnostics.

The server loads the nearest solution at or above the folder the agent starts in:
`Scpp.slnx` from the repository root, or a component's own solution from inside
that component. Start from the root to analyze every project.

It needs the .NET SDK from `global.json` and access to nuget.org at each start;
`dotnet tool exec` downloads the pinned version on first use. Restore the
solution first with `dotnet restore Scpp.slnx`. Claude Code asks once to approve
the server when you run it interactively. If a slow first download makes it time
out, reconnect it from `/mcp`.

To upgrade, change the version in both files. Do not move it to
`.config/dotnet-tools.json`: that file is a shared build input in `nx.json`, so
changing it selects every project and requires new API image versions.

## GitHub Actions and affected selection

`.github/workflows/ci.yml` runs on pull requests, pushes to `main`, and manual
runs. It checks out the actual PR head with full history. `eng/baseline.mjs`
compares that head with its merge base with the target branch's SHA from the PR
event. It never treats GitHub's synthetic PR merge commit as the head.

On `main`, the script queries successful **push** runs of this same `ci.yml`,
excluding the current run. It compares with the latest successful run's commit,
so changes from failed or cancelled intervening runs remain included. A missing
baseline, inaccessible Actions history, missing commit, or non-ancestor after a
force push triggers a full check. Manual runs always check everything. Repository
and Actions token permissions are read-only. Superseded PR runs are cancelled;
production runs on `main` are serialized without interrupting an active deploy.
GitHub keeps at most one pending run per concurrency group, so a newer pending
push may replace an older pending push. The successful baseline still includes
changes from those cancelled runs.

`eng/select-projects.mjs` delegates project selection to Nx. Each app's lockfile
is part of its own inputs. `nx.json` declares shared workflow, `eng`, root tooling,
and SDK inputs so their changes affect every project. `.nxignore` excludes Markdown
from affected selection and task hashing. Markdown-only changes
(including app READMEs) select no projects and finish successfully without
installing or running apps. When adding another shared configuration file, add
it to `sharedGlobals` so affected selection and task hashes both include it.

## Production deployments

After every selected project's checks pass, `ci.yml` publishes affected websites
on pushes to `main`. PRs only validate. A manual **CI → Run workflow** run targeting
`main` checks and publishes both websites; manual runs on other branches only
validate. Enable **sites_only** to build/test/deploy just the websites, for example
after changing frontend configuration variables. This skips API images and needs
no API version bump. From the CLI, use `gh workflow run ci.yml --repo=scppnl/website --ref=main -f sites_only=true`.
Markdown-only pushes publish nothing. Shared tooling or workflow
changes affect both sites. The first push containing this deployment workflow
therefore publishes both.

| Project | Existing Worker | Production URL |
| --- | --- | --- |
| `frontpage-association` | `scpp-association` | https://scpp-association.de-wildert-penp.workers.dev |
| `frontpage-foundation` | `scpp-foundation` | https://scpp-foundation.de-wildert-penp.workers.dev |
| `api-gateway` | `scpp-api-gateway` | https://scpp-api-gateway.de-wildert-penp.workers.dev |

The explicit deployment allowlist lives in `eng/production.mjs`. Adding an Nx
project only registers it for checks, not production publishing. Both Workers
belong to **De Wildert PenP**, account `92f5552d0543ddca6c17f012ab294a9f`.
These existing Workers do not use Cloudflare Builds or custom domains.
`scpp-api-gateway` is a TypeScript code Worker that serves the contact and booking APIs
from one hostname by path. It has its own `deploy-gateway` job (`eng/gateway.mjs`), not
the static-site deploy. See the [gateway guide](src/foundation/api-gateway/README.md).

### One-time credential setup

Keep repository secrets `CONTACT_TURNSTILE_SITE_KEY` and
`BOOKING_TURNSTILE_SITE_KEY` for the frontend builds. These site keys are public
in browser assets. API verification secret keys are already stored in Google
Secret Manager and attached to their Cloud Run services; repository secrets
`CONTACT_TURNSTILE_SECRET_KEY` and `BOOKING_TURNSTILE_SECRET_KEY` are not needed.
See the [contact guide](src/shared/contact-api/README.md#turnstile-github-and-cloudflare-deployment-setup)
and [booking guide](src/foundation/booking-api/README.md) for widget and runtime details.

The existing **production** environment is limited to `main` and contains these
non-secret variables for keyless Google authentication:

| Environment variable | Value |
| --- | --- |
| `GCP_WORKLOAD_IDENTITY_PROVIDER` | `projects/979979719406/locations/global/workloadIdentityPools/github/providers/scppnl-website` |
| `GCP_SERVICE_ACCOUNT` | `github-deployer@websites-514515.iam.gserviceaccount.com` |

The API job declares this environment and requests `id-token: write` to exchange
GitHub's identity through Workload Identity Federation. No Google key or new
GitHub secret is required. The deployer has Cloud Run Developer access only to
the existing services and Service Account User access to their runtime accounts.
It cannot create services, change IAM, read secrets or push images.

The existing GitHub **production** environment also contains the Cloudflare
configuration. Its branch policy allows only the selected **branch** `main`
without a required reviewer. Environment variable `CLOUDFLARE_ACCOUNT_ID` holds
the account ID above, and environment secret `CLOUDFLARE_API_TOKEN` holds an
account-owned token with **Editor** access scoped only to `scpp-association`
and `scpp-foundation`; add `scpp-api-gateway` to that scope.
See [Workers authorization](https://developers.cloudflare.com/workers/authorization/workers/#wrangler).
No zone or DNS permissions are needed for these existing `workers.dev` targets.
Never commit the token or paste it into a command argument or chat.

For a new environment, an authenticated administrator can use the GitHub CLI:

```sh
gh api --method PUT repos/scppnl/website/environments/production --input - <<'JSON'
{"wait_timer":0,"reviewers":[],"deployment_branch_policy":{"protected_branches":false,"custom_branch_policies":true}}
JSON
gh api --method POST repos/scppnl/website/environments/production/deployment-branch-policies \
  -f name=main -f type=branch
gh variable set CLOUDFLARE_ACCOUNT_ID --repo scppnl/website --env production \
  --body 92f5552d0543ddca6c17f012ab294a9f
gh secret set CLOUDFLARE_API_TOKEN --repo scppnl/website --env production
```

The last command securely prompts for the token. Inspect an existing environment
before using these initialization commands so unrelated policies are preserved.
Missing credentials or a different account ID fail deployment explicitly.

### Artifacts, verification and recovery

The check job exports website selection only after all selected builds and tests
pass, then uploads each site's public asset directory as a separate, seven-day
artifact tied to the commit SHA. Deploy jobs install the locked app tooling,
restore and validate those assets, and run the pinned Wrangler without rebuilding.
Only the publish step receives Cloudflare credentials. Each deployment message
records the commit SHA; the Actions summary includes the Worker, URL, commit and
publish/smoke outcomes.

Smoke checks compare the live homepage, an internal route, a JavaScript asset
and the 404 page with the tested artifact bytes, and verify the trailing-slash
redirect. They retry six times with five seconds between attempts and a
15-second timeout per request. Persistent errors fail the workflow.

Publishing the two Workers is independent: one site's successful deployment
remains live if the other fails. A publish or smoke failure fails the whole
workflow, so it does not advance the successful-push baseline. The next push
includes outstanding changes from failed or cancelled runs. After fixing
credentials or a transient failure, retry failed jobs while artifacts are still
available, or dispatch a new CI run on current `main` to rebuild and publish both.
Avoid rerunning old commits, which can replace newer production content.

For rollback, select the affected Worker in Cloudflare's **Deployments** view and
roll back to the intended previously deployed version (identified by its commit
message). With a matching scoped token and account configured locally, run
`npx --no-install wrangler rollback <version-id>` from that app's directory.
Rollback does not change Git: follow it with a revert/fix on `main` before the
next deployment. The first deployment has no earlier version to restore.
For initial acceptance, verify a PR checks without publishing and the first
successful `main` push deploys both sites with passing smoke checks.

### Cloud Run API deployments

After each selected image is pushed and its manifest verified, CI exposes its
service name and digest to an independent API deployment matrix. Only `main`
pushes and manual runs deploy; PRs and other branches only validate. Full manual runs
select all four APIs and need unused versions for each; **sites_only** runs skip APIs.
Changes to CI tooling alone do not select API images.
No API selection means no
API deployment. Main runs remain serialized.

| Service | Production URL | Expected `GET /` text | Main endpoint |
| --- | --- | --- | --- |
| `contact-api` | https://contact-api-979979719406.europe-west4.run.app | `Contact API` | `POST /contact` |
| `booking-api` | https://booking-api-979979719406.europe-west4.run.app | `Booking API` | `POST /bookings` |
| `auth-api` | https://auth-api-979979719406.europe-west4.run.app | `Auth API` | `GET /auth/google` |
| `access-api` | https://access-api-979979719406.europe-west4.run.app | `Access API` | `POST /access/requests` |

Cloud Run uses the exact verified manifest digest through the Artifact Registry
Docker Hub mirror:
`europe-west4-docker.pkg.dev/websites-514515/dockerhub/scppnl/<service>@sha256:<digest>`.
It never pulls directly from `docker.io`. Deployment updates only the image on
existing services in project `websites-514515`, region `europe-west4`. Runtime
accounts, port 8080, min/max instances 0/3, timeout 30s, ingress, public access,
CORS and Turnstile hostname environment values, and Secret Manager attachments
are already managed in Google Cloud and carry over to new revisions.

`contact-turnstile-secret-key:latest` supplies `CONTACT_TURNSTILE_SECRET_KEY`;
`booking-turnstile-secret-key:latest` supplies `BOOKING_TURNSTILE_SECRET_KEY`.
`auth-google-client-secret:latest` supplies `AUTH_GOOGLE_CLIENT_SECRET` and
`auth-session-keys:latest` supplies `AUTH_SESSION_KEYS` for the auth API, once its service exists.
CI does not read these values or pass them to deployment or image builds.
Frontend hosting and API base URL settings are separate from this deployment.

Each service's `GET /` must return HTTP 200 and its exact identity text. Smoke
checks reject redirects and retry six times with five-second delays and a
15-second request timeout. The run summary records service, URL, revision,
manifest digest, commit and outcomes. A deploy or smoke failure fails the run;
one API's successful deployment stays live if the other fails. There is no
automatic rollback.

Publication can partly fail: verified successes still deploy, while the image
publication job and overall workflow remain failed. Unverified images never
deploy, even if their pushes succeeded. See [publication recovery](#publish-api-images-to-docker-hub)
before rerunning publication. If publication succeeded and only deployment failed,
rerun just the failed deployment jobs while keeping the successful publication
job's outputs; do not rerun the successful Docker job. A new push or manual run
repeats publication and requires unused versions for all selected images.
Avoid rerunning old commits that could replace newer deployments.

Cloud Run retains earlier revisions. Select a known good revision from prior
run summaries or the Cloud Run console and move traffic back in the console.
An operator with CLI access can alternatively use:

```sh
gcloud run services update-traffic <service> --project=websites-514515 --region=europe-west4 --to-revisions=<revision>=100
```

Rollback does not change Git; follow it with a revert/fix and a fresh version on
`main` before the next deployment. The first real automated deployment happens
on the next merge to `main` with unused API versions (this change bumps both to
`0.0.4`). Confirm the run summaries, then check `GET /` at both URLs above.

## Onboarding a project

Add a `project.json` with a unique name, explicit targets and outputs. Use existing
commands through `nx:run-commands`, set the correct `cwd`, and include source,
configuration, and lockfiles in inputs. The default inputs cover project files
except Markdown and generated directories. Declare dependencies with
`implicitDependencies` (or an appropriate Nx plugin) so Nx includes consumers
when a dependency changes; add `^build`/`^restore` task dependencies where needed.

For a separate npm project, commit its lockfile and set
`"metadata": { "ci": { "npm": true } }`. `eng/install.mjs` discovers that metadata
and runs `npm ci` in the project root. No hard-coded application list needs an
update. Add its lockfile path to the workflow's npm cache paths if it is outside
`src/apps/*`. CI automatically runs any registered `build` and `test` targets.

## APIs and .NET components

`Scpp.slnx` is the root .NET solution. The component solution is
`src/foundation/booking-api/Scpp.Foundation.Booking.Api.slnx`; both contain the API
under the component's `src/` directory and its MSTest unit tests under `tests/`.
The booking API references `Scpp.Foundation.Booking.Contracts`, a separate .NET
class library in the same component containing its public request DTOs. Both
solutions include it, and the booking component's Nx inputs cover its sources.
`global.json` selects .NET 10 starting at 10.0.404, allows stable feature-band
updates within .NET 10 (`latestFeature`), and disallows prereleases.

The shared contact API follows the same layout in `src/shared/contact-api/`,
with component solution `Scpp.Shared.Contact.slnx` and these projects:

- `src/Scpp.Shared.Contact.Api`: the slim minimal API host with Native AOT enabled,
  validation, submission orchestration, result models and service interfaces.
- `src/Scpp.Shared.Contact.Models`: shared contact request models in a class library
  without dependencies on ASP.NET Core.
- `src/Scpp.Shared.Contact.Domain`: immutable normalized submission models.
- `src/Scpp.Shared.Contact.Infrastructure`: Turnstile verification and the logging
  submission destination, referencing Domain.
- `tests/Scpp.Shared.Contact.Api.UnitTests`: MSTest tests for service behavior,
  HTTP endpoints and logging.

All five projects are also in `Scpp.slnx` and belong to the `contact-api` Nx
component, so changes to any layer also build and test the API. The API host
references Domain, Infrastructure and Models and wires their dependencies.
`GET /` returns HTTP 200 with plain text `Contact API`. `POST /contact` validates
and emails requests from both sites through
`https://contact-api-979979719406.europe-west4.run.app/contact`.
Association messages go to `info@scpp.nl`; foundation messages go to
`bestuur@blokhutdewildert.nl` (from `noreply@blokhutdewildert.nl`) and `info@scpp.nl` (from `noreply@scpp.nl`), with the
visitor as Reply-To.
Set repository Actions variable `CONTACT_API_BASE_URL` to
`https://contact-api-979979719406.europe-west4.run.app` after verifying delivery,
then run CI with `sites_only=true` to enable both `/contact` pages. See the [contact API guide](src/shared/contact-api/README.md)
for its contract, local setup and frontend configuration.

```sh
DOTNET_ENVIRONMENT=Development dotnet run --project src/shared/contact-api/src/Scpp.Shared.Contact.Api -- --urls http://localhost:5081
curl http://localhost:5081/
npm run nx -- run contact-api:test
```

The booking API uses the slim minimal API host with Native AOT enabled. `GET /` returns
HTTP 200 with plain text `Booking API`. First inject `BOOKING_TURNSTILE_SECRET_KEY`
and `Turnstile__AllowedHostnames__0=localhost` from your development configuration
(see the [booking API guide](src/foundation/booking-api/README.md)), then run:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/foundation/booking-api/src/Scpp.Foundation.Booking.Api -- --urls http://localhost:5080
curl http://localhost:5080/
```

The foundation auth API follows the booking layout in `src/foundation/auth-api/`, with
component solution `Scpp.Foundation.Auth.Api.slnx`: the host `Scpp.Foundation.Auth.Api`
(Native AOT), the DTO library `Scpp.Foundation.Auth.Contracts` and the MSTest project
`Scpp.Foundation.Auth.Api.UnitTests`, all also in `Scpp.slnx` and in the `auth-api` Nx
project. `GET /` returns `Auth API`; `GET /auth/google` starts the Google Workspace
sign-in. See the [auth API guide](src/foundation/auth-api/README.md) for the flow, secrets,
Google client setup, rotation and rollout. Run it locally on port 5082, the port the
foundation frontend's development setting expects:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/foundation/auth-api/src/Scpp.Foundation.Auth.Api -- --urls http://localhost:5082
```

The foundation access API (toegangsverzoeken) is in `src/foundation/access-api/`, with component
solution `Scpp.Foundation.Access.Api.slnx`: the host `Scpp.Foundation.Access.Api` (Native AOT), the DTO
library `Scpp.Foundation.Access.Contracts` and the MSTest project `Scpp.Foundation.Access.Api.UnitTests`,
all also in `Scpp.slnx` and in the `access-api` Nx project. Members ask for access to the clubhouse locks
(`POST /access/requests`, any signed-in user); managers, members of the configured Google Workspace
group, list and decide on them (`/access/requests`, `/access/requests/{id}/decision`). It is reached
through the gateway at `https://api.blokhutdewildert.nl/access/requests` and authenticates callers with
the bearer token the auth API hands out (`POST /auth/token`). Submitting (`POST /access/requests`)
validates the request and stores it in Firestore with the requester from the token; managers list,
read, decide and withdraw decisions, which the foundation site's `/beheer/toegangsaanvragen` page uses.
Changing a decision names the request's `revision` in `If-Match` and is refused (`412`) when the request
changed since.
An access policy per category (`GET /access/policies`, `PUT /access/policies/{category}`), which managers set on the
site's Toegangsbeleid page, can approve a request at once or take no requests in a category; see
[Toegangsbeleid](src/foundation/access-api/README.md#toegangsbeleid) and, for the Workspace role and groups it needs,
[infra](infra/README.md#roll-out-the-access-policy).
See the
[access API guide](src/foundation/access-api/README.md). Run it locally on port 5083 (it needs a
Firestore emulator on port 8085, see the guide):

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/foundation/access-api/src/Scpp.Foundation.Access.Api -- --urls http://localhost:5083
```

### API authentication

APIs that need a signed-in user use `src/shared/api-authentication` (`Scpp.Shared.Api.Authentication`, see its
[README](src/shared/api-authentication/README.md)): offline validation of the auth API's bearer tokens, a fallback policy
that closes every route that does not opt out, and policies for permissions. The booking API uses it; the access API
still has its own copy.

### API responses and tracing

The four APIs share one library, `src/shared/api-hosting` (`Scpp.Shared.Api.Hosting`, see its
[README](src/shared/api-hosting/README.md)), so a change to it selects, builds and releases all four
APIs. It holds the response contract, error handling, Serilog setup and OpenTelemetry tracing.
The booking API also uses `src/shared/firestore` (`Scpp.Shared.Firestore`, see its
[README](src/shared/firestore/README.md)), its client for the Firestore REST API.
The auth and access APIs share `src/shared/google-groups` (`Scpp.Shared.GoogleGroups`, see its
[README](src/shared/google-groups/README.md)), the lookup of Google Workspace security groups.

Every JSON response has the same envelope, whether it succeeds or fails:

```json
{ "data": null, "error": { "status": 400, "code": "validation-failed", "message": "…", "fields": { "start": ["…"] } },
  "trace": { "traceId": "4bf92f3577b34da6a3ce929d0e0e4736" } }
```

`data` is the payload (or `null`), `error` is `null` on success, and `fields` only appears for
validation errors. `trace.traceId` is the W3C trace id, also sent as the `X-Trace-Id` header (which
CORS exposes to the sites), so a failure a visitor reports can be found in Cloud Trace and in the logs
(`TraceId`). Endpoints that used to answer `204` answer `200` with an empty envelope. The API gateway's
own errors use the same shape. Not enveloped, but still given `X-Trace-Id`: `GET /` (smoke text),
`GET /auth/jwks` and the OAuth redirects of the auth API.

The APIs export traces to Google Cloud Trace through the Telemetry API (OTLP) when
`Telemetry__Enabled=true` and `Telemetry__ProjectId` are set; Terraform sets both and grants the runtime
accounts `roles/telemetry.tracesWriter` (see [infra/README.md](infra/README.md) for the one manual
IAM step). Without these settings nothing is exported, which is the default for local development and
tests. Cloud Trace is free for the first 2.5 million spans a month.

### Foundation sign-in

The foundation site has a Google Workspace sign-in page at `/inloggen` and a "no access"
page at `/inloggen/geen-toegang`. Both are frontend-only: they are `noindex`, linked only
from the footer, and the sign-in button is a link to `{AUTH_API_BASE_URL}/auth/google`
(`?prompt=select_account` for "Ander account kiezen"). There are no local accounts.
Set repository Actions variable `AUTH_API_BASE_URL` to the auth API origin (HTTPS, no path):
`https://auth.blokhutdewildert.nl` in production, which is on the same site as the website so
the session cookie reaches it. Its default is empty: the button is disabled with an unavailable
notice. Local development uses `http://localhost:5082`. The [auth API](src/foundation/auth-api/README.md)
verifies the Google account's Workspace domain (`scpp.nl` or `blokhutdewildert.nl`) itself,
since Google's `hd` hint accepts one domain, and redirects other accounts to
`/inloggen/geen-toegang`. Set the variable only after the API is deployed and verified,
following the auth guide's rollout steps, then run CI with `sites_only=true`.

The lock access form (`/toegang-aanvragen`) sends its request to the access API, with a bearer token it
gets from the auth API (`POST /auth/token`). Set Actions variable `ACCESS_API_BASE_URL` to the gateway
origin, `https://api.blokhutdewildert.nl` (HTTPS, no path), after the access API 0.0.2 is deployed
(its `Access__Firestore__ProjectId` is set by Terraform), then run CI with `sites_only=true`. Local
development uses `http://localhost:5083`. While it is empty, sending fails and the form says so.

### Booking requests

`POST /bookings` accepts the foundation website's booking JSON. The planned
production endpoint is `https://booking-api-979979719406.europe-west4.run.app/bookings`. Accepted requests are logged
once at Information level with the booking fields, including
contact details and remarks, and return `201` with the booking's id. A booking is stored in
Firestore (`booking-requests`) and refused with `409 slot-unavailable` when a chosen daypart is held;
`GET /bookings/availability` lists the held dayparts. After validation and verification, the API
emails `bestuur@blokhutdewildert.nl` from the Workspace mailbox `noreply@blokhutdewildert.nl`, shown as
"Blokhut De Wildert" (as are the status mails to renters and the access API's mails), with the
applicant in Reply-To. `201` means the booking is stored and Gmail accepted the notification; email failure
returns `503` and no successful receipt, and the same request can be sent again. A fresh `turnstileToken` and a
`submissionId` (a lowercase UUID, the same for a retry) are
required; tokens and secrets are excluded from receipt logs. See the
[booking API guide](src/foundation/booking-api/README.md#storage-and-availability).

```sh
curl -i http://localhost:5080/bookings \
  -H 'Content-Type: application/json' \
  --data '{"name":"Test Renter","organisation":"","email":"renter@example.org","phone":"","building":"beide","groupType":"family","date":"2099-06-04","dayparts":["ochtend","middag"],"guests":30,"remarks":"","submissionId":"2f0f4d3c-6a53-4a47-9d2a-0b5d3f6a9c11","turnstileToken":"<fresh-token>"}'
```

The API validates required name/email, email format, building (`groot`, `klein`,
`beide`, `terrein`), group type (`family`, `school`, `business`, `other`), date
(today or later in Europe/Amsterdam), distinct nonempty dayparts (`ochtend`,
`middag`, `avond`), and an integer guest count from 1 to 65. Organisation, phone,
and remarks are optional. Invalid requests return HTTP 400 without logging a
booking payload. Rule validation returns a problem response with camel-case field
keys under `errors`; malformed JSON and incompatible JSON types also return 400.
JSON serialization uses source-generated metadata for Native AOT.
After field validation, Siteverify must confirm success, action `booking`, and an
exact allowed frontend hostname. Failed verification returns `403`; provider
errors return `503`. Neither logs a booking receipt.

For local form submission, run the API in Development as above and run `npm start`
in `src/apps/frontpage-foundation`. The development frontend calls
`http://localhost:5080/bookings`; the API's Development CORS configuration
allows `http://localhost:4200`.
Set `BOOKING_TURNSTILE_SITE_KEY` for the frontend and use matching development
widget credentials on the API as described in the booking API guide.

For production, set repository Actions variable `BOOKING_API_BASE_URL` to the API
origin only after verifying actual email delivery. Its default
is empty: submission is disabled with an unavailable notice; the price calculator
remains usable. A booking site key is also required. Configure the API's explicit
allowed frontend origins, for example
`Cors__AllowedOrigins__0=https://foundation.example.org`. No origins are allowed
by default outside Development; wildcard origins and credentials are not enabled.
Use HTTPS API and frontend origins in production. The API runs on Cloud Run as
described in [production deployments](#cloud-run-api-deployments); frontend URL
configuration remains a separate change.
The API also requires `BookingEmail__From`, `BookingEmail__To`, and the Secret
Manager-backed `BOOKING_GMAIL_OAUTH_JSON`. See the [booking Gmail rollout guide](src/foundation/booking-api/README.md#gmail-configuration-and-rollout)
for mailbox consent, secret bootstrap, form activation and recovery. Image-only CI
deployment does not configure these values.
All four APIs route Microsoft `ILogger<T>` events through Serilog to readable console
output. The default minimum level is Information, with Microsoft.AspNetCore and
System at Warning. Each event includes its timestamp, level, logger category,
message, remaining structured properties, and exception when present. Application
name, environment, and `BeginScope` properties enrich the events.

Serilog records one completion event per HTTP request with method, path, status,
and duration; unhandled exceptions and HTTP 5xx responses use Error. Application
code should inject `ILogger<T>` and use structured message templates, such as
`logger.LogInformation("Completed operation {OperationId}", operationId)`.
Keep raw HTTP bodies and credentials out of request completion logs. The booking
submission log described above is the temporary booking contract; the contact API
retains its established normalized submission log contract. Sinks and
levels are configured explicitly in each API's `LoggingSetup` to preserve Native
AOT compatibility; the host owns logger disposal and flushing. This logging setup
is required when creating an API, as described in `AGENTS.md`.
Serilog 4.4 disables reflection-based object destructuring in trimmed/native
builds. Use named scalar properties and collections in message templates rather
than relying on `{@Object}` to reflect over arbitrary objects.

CI registers the components as Nx projects `access-api`, `auth-api`, `booking-api` and `contact-api`. An affected
run restores, builds Release, and runs MSTest without rebuilding or restoring.
The separate Docker job publishes Native AOT executables and builds images for
affected projects with a `docker` target, after the check job passes. It runs on
Ubuntu 24.04 with `clang` and `zlib1g-dev`, targets Linux amd64, and checks out the
same commit as the check job. On pushes to `main`, CI pushes affected images to
Docker Hub after building them. Full manual runs on `main` publish all four APIs; PRs and
manual runs on other branches only build, and PRs also check that each selected API's
version tag is still unused (see below). A Docker build or publication failure
fails the workflow and keeps those changes in the next main run's affected selection. Manual runs build
all registered images unless **sites_only** is enabled; Markdown-only and frontend-only changes build none.
All four APIs have `publish` and `docker` targets and participate in these image builds.
API sources, tests, project configuration, and component solutions affect only
their own API; the root solution affects all four APIs.
Frontend-only changes select only the corresponding frontend. Shared SDK,
build/package configuration, and CI tooling changes affect every project, so all
of them are built and tested.

API images are selected more narrowly. Changes limited to CI orchestration (`eng/`,
`.github/`, the root `package.json` and `package-lock.json`, `nx.json`, `.nvmrc` and
`.npmrc`) still build and test every project but publish no images, because they
cannot change image contents. Everything else that selects an API (its own files,
the root solution, SDK and build properties, `.editorconfig`, `.dockerignore`)
needs an image and therefore an unused version. `eng/select-projects.mjs` reports
both lists as `projects` and `imageProjects`. The check job summary explains why each
API was selected: the compared commits, the changed files in its project and the shared
files that selected it.
Markdown-only changes select no projects.

```sh
npm run nx -- run booking-api:test
npm run ci -- --files=src/foundation/booking-api/src/Scpp.Foundation.Booking.Api/Program.cs
npm run dotnet -- restore Scpp.slnx
npm run dotnet -- build Scpp.slnx
npm run dotnet -- test Scpp.slnx
```

All .NET projects inherit warning level `9999` from `Directory.Build.props`.
Release builds treat compiler, analyzer, MSBuild, trimming, and Native AOT warnings
as errors; Debug builds report warnings without failing. The orchestration helper
restores, builds, and tests with Release settings.

Builds also enforce the warning-level C# style rules in `.editorconfig`, including
braces around control-flow bodies, in production and test projects. XML
documentation generation enables unused-import analysis (`IDE0005`); missing
public documentation (`CS1591`) remains covered by the approved suppression list.

The shared `NoWarn` list is the approved baseline. Additional exceptions use
`SuppressMessage` attributes at the affected member or type, with a justification:
fixed Google/Cloudflare protocol URLs (`S1075`), private delivery exceptions
(`S3871`), and failure logging that deliberately excludes provider exceptions to
protect credentials and message data (`S6667`). Fix other diagnostics in code
rather than expanding suppressions or lowering rule severities.

### Build and run the API images

Use Ubuntu 24.04 amd64, matching CI and the runtime image, with the selected .NET
SDK, Docker, `clang` and `zlib1g-dev` installed. Run from the repository root:

```sh
npm run nx -- run booking-api:docker
docker run --rm -p 8080:8080 --env BOOKING_TURNSTILE_SECRET_KEY --env Turnstile__AllowedHostnames__0 booking-api:ci
```

Then `curl http://localhost:8080/` returns `Booking API`. The uncached `docker`
target first runs the uncached `publish` target, publishing the API project in
Release for `linux-x64`, self-contained with Native AOT, into
`artifacts/publish/booking-api/`. Publishing performs its own RID-specific restore
and compilation. To perform those steps separately:

```sh
npm run nx -- run booking-api:publish
docker build --platform linux/amd64 -f src/foundation/booking-api/Dockerfile -t booking-api:ci .
```

For the contact API, use the same prerequisites and run from the repository root:

```sh
npm run nx -- run contact-api:docker
docker run --rm -p 8081:8080 contact-api:ci
```

Then `curl http://localhost:8081/` returns HTTP 200 with plain text `Contact API`.
The host publishes the native executable into `artifacts/publish/contact-api/`
before Docker packages it. To publish and build separately:

```sh
npm run nx -- run contact-api:publish
docker build --platform linux/amd64 -f src/shared/contact-api/Dockerfile -t contact-api:ci .
```

Each Dockerfile only packages its API's published files. All use the .NET 10 Ubuntu
Noble chiseled runtime-dependencies image with globalization support, run the
native executable as the image's non-root user, and listen on port 8080. The
root `.dockerignore` permits publish artifacts while excluding debug symbols
and local secrets; changing it affects API builds.

To opt another API into image builds, register an uncached Nx `docker` target
depending on its own uncached `publish` target. Use a dedicated publish directory,
Dockerfile and image tag, and include `.dockerignore` in that project's inputs.
CI discovers Docker targets from the checked affected projects and exports them
as the check job's `containers` output. Image builds need no API allowlist or
hosting credentials. Docker Hub publication explicitly registers the APIs in
`eng/publish-containers.mjs`; register new publication targets there as well.

### Publish API images to Docker Hub

In repository **Settings → Secrets and variables → Actions**, configure repository
variable `DOCKER_HUB_USER` as `scppnl` and repository secret `DOCKER_HUB_KEY` as a
Docker Hub token with read/write access to `scppnl/access-api`, `scppnl/auth-api`,
`scppnl/booking-api` and `scppnl/contact-api`. A new image such as `scppnl/auth-api` must be allowed before its first
push: create the public repository under the `scppnl` organization (Cloud Run pulls it
through the Artifact Registry cache, which only reads public images) or confirm the token
may create it. Only eligible main runs log in; the key is supplied only to
the login action, which logs out at job completion.

CI uses each API project's evaluated Release `Version` as its exact image tag:
`scppnl/access-api:<Version>`, `scppnl/auth-api:<Version>`, `scppnl/booking-api:<Version>` and
`scppnl/contact-api:<Version>`. The versions
are independent. There is no `latest`, `v` prefix, or commit tag.
Versions must be valid Docker tags; for example, `1.2.3-rc.1` is supported but
SemVer build metadata containing `+` is not. Local builds still use `<api>:ci`.

Pull requests run the same tag lookup read-only before building images
(`node eng/publish-containers.mjs check`): it never logs in or pushes, and fails the PR
naming every selected API whose version tag already exists. This catches a missing bump
before merge, because a failed `main` run keeps the successful-push baseline behind and
repeats the failure on every later push. The check is anonymous, so a registry that cannot
answer (for example a rate limit) only warns; the publish step on `main` still fails closed.

Before pushing anything, CI checks that every selected version tag is absent.
An existing tag fails the job with a request to bump that API's `.csproj`
`Version`; authentication, rate-limit, or registry errors also fail the job.
The already-built images are retagged and pushed without rebuilding. CI verifies
the published manifests against the built images and records each verified image
reference, manifest digest, and source commit in the run summary.

Bump the version of each selected API whenever its tag has already been
published. This applies to manual runs, reruns, API test changes, and changes to shared
SDK or build configuration that select all APIs. A manual **CI → Run workflow →
main** run publishes all four APIs unless **sites_only** is enabled. Use that option
for frontend configuration changes; full runs need unused versions for every API.

Main runs are serialized, and CI refuses to overwrite existing tags. Publication
across repositories is not atomic: if one image is pushed before another fails,
bump the version of any already-published API selected on retry, fix the failure,
and push or dispatch again. A push can also succeed before verification fails;
check Docker Hub when recovering. The summary preserves verified partial results.
Verified partial successes still deploy to Cloud Run, but publication failure keeps
the overall workflow failed. Images that fail verification are not deployed.
These guards apply to this workflow; Docker Hub immutability settings are unchanged.
Each verified image is exported as a service/digest job output for the
[Cloud Run deployment job](#cloud-run-api-deployments).

### API hosting infrastructure

The Google Cloud Run hosting of the APIs (services, runtime accounts, Turnstile and auth secret
containers, the Docker Hub image cache and the keyless GitHub login) is described as
Terraform in [`infra/`](infra/README.md). Pull requests run offline checks and a read-only
production plan for hosting changes (forks and billing-only changes run offline checks
only). After merge, the Terraform workflow
waits for approval in the `infrastructure` environment, then plans and applies any
changes. Review the PR's plan before approving; the infrastructure guide also covers
local recovery.

`eng/dotnet.mjs` accepts explicitly supplied, existing project or solution paths,
resolved from the repository root; absolute paths and multiple paths also work.
Restore must run first. Build uses Release and `--no-restore`; test uses Release,
`--no-restore`, and `--no-build`, requiring the earlier build. SDK selection runs
from the repository root, and every child failure propagates to the caller.

For another .NET component, follow the booking API's `project.json`: register
explicit restore, build, and test targets through `eng/dotnet.mjs`, with build
depending on restore and test depending on build. A component solution should
include both its sources and tests. Explicitly model project references and
shared library dependencies in Nx; a `dotnet` command alone does not teach Nx
the .NET project graph. Shared `Directory.Build.*`, `Directory.Packages.props`,
NuGet config, and SDK/tool configuration are global inputs. Add other shared
imports as needed. Keep **all .NET targets** at `cache: false` until restore
behavior, generated files, runtime/configuration variants, and complete outputs
such as `bin` and `obj` have been verified for caching.
