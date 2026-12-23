# Infrastructure (Terraform)

Terraform for the Google Cloud hosting of the contact, booking and auth APIs: Cloud Run
services, their runtime accounts and secrets, the Firestore database, the Docker Hub image
cache, and the keyless GitHub Actions login. Frontends stay on Cloudflare and are not described
here. GitHub Actions checks and plans pull requests, then applies changes on `main`
after approval in the `infrastructure` environment.

| | |
| --- | --- |
| Project | `websites-514515` (number `979979719406`) |
| Region | `europe-west4` |
| State | Cloud Storage bucket `websites-514515-tfstate`, prefix `production` |

## Layout

```
infra/
├── ci/                    change detection, tests and plan summaries for GitHub Actions
├── modules/
│   ├── cloud-run-api/     one API: runtime account, secret + access, Cloud Run service,
│   │                      public access, deploy-account grants. Has offline tests.
│   └── github-deployer/   keyless GitHub login: identity pool, provider + condition,
│                          deploy account
├── billing-guard/         separate root module: the monthly budget and the function that
│                          switches billing off. Own state; see its README.md
└── production/            root module for the hosting (owns the state bucket)
    ├── project.tf         enabled APIs, state bucket
    ├── registry.tf        Docker Hub pull-through cache
    ├── github.tf          module "github_deployer"
    ├── apis.tf            the list of APIs (local.apis) and module "apis"
    ├── firestore.tf       the Firestore database, TTL fields, and which APIs may use it
    ├── auth.tf            secret containers for the auth API's Google client secret and session keys,
    │                      and the auth.blokhutdewildert.nl Cloud Run domain mapping
    ├── outputs.tf         API URLs and the two GitHub variable values
    └── locals.tf          project, region, repository IDs
```

A second environment would be a sibling folder of `production/` that reuses the same
modules. `infra/.gitignore` and `infra/.editorconfig` live here on purpose: the root
versions of those files are inputs of every Nx project, so changing them would select
every API for a rebuild and republish.

`billing-guard/` is deliberately not part of `production/`. `production/` is
applied by CI; the budget guard needs rights on the billing account, which the CI
deploy account must never get, and a separate state means an apply in one root cannot
touch the other. Apply it from a workstation only. Its state uses prefix `billing-guard`
in the same bucket.

## What Terraform owns

| Terraform manages | Terraform does **not** manage |
| --- | --- |
| Enabled Google APIs | Secret **values**, including Turnstile keys and Gmail OAuth credentials: add them with `gcloud secrets versions add` so they stay outside Terraform state. |
| Docker Hub cache repository, and read access to it for the deploy account | The running **image**: CI deploys it. Terraform ignores `image`, so applying never rolls an API back. |
| Runtime and deploy service accounts | The GitHub environment variables: copy them from the outputs. |
| Secret containers and who may read them | Frontends, Cloudflare, Docker Hub |
| Cloud Run services: environment variables, secret reference, runtime account, scaling, timeout, public access | Cloud Run revisions and traffic: CI creates them; roll back with `gcloud run services update-traffic`. |
| The `auth.blokhutdewildert.nl` Cloud Run domain mapping | DNS records (Cloudflare) and Search Console ownership of the domain |
| Identity pool, GitHub provider and its condition | |
| The Firestore database, its TTL fields, and which APIs may use it | Firestore **documents**: the APIs write them. |
| The state bucket | |

All IAM is additive (`*_iam_member`), so Terraform never removes access it does not
know about.

## Booking WebKeys

Reservation WebKeys are one Bold share with a WebKey link per completed reservation, made and mailed inside the booking
API's own request. There is no job, no scheduler and no extra image: if making or mailing a key fails, the reservation page
shows it as failed and a manager handles the rental by hand. See the
[booking API README](../src/foundation/booking-api/README.md#reservation-webkeys) for how it works.

`booking-web-keys.tf` owns what the feature needs, and it exists whether or not the feature is on:

| What | Notes |
| --- | --- |
| The `booking-bold-api-key` secret container | Upload the Bold API key as a version, outside Terraform: `{"key_id": "...", "secret": "..."}` (the same form as the access API's). |
| The Cloud KMS key ring `booking-web-keys` and key `reservation-web-key-urls`, and the booking API's access to it | The links are stored encrypted with this key. |
| `local.booking_web_keys_enabled` | The switch, `true` (on) in the repository. When `true`, `apis.tf` adds `local.booking_web_key_env` and the secret to the booking API. |

The environment holds the Bold organization (`142540`), the front doors of the two buildings (`162489` large, `162680` small),
and the device group with both front doors (`1891`). Renters have no Bold account: Bold needs a user to receive each share,
so each reservation gets a temporary Bold user named after the renter (set to be removed by Bold automatically),
and the renter gets only the link. The production host of the links is not documented; the API accepts any
`https://*.boldsmartlock.com` link.

### Switching on

The switch is on in the repository. It was switched on with the real doors, without the test-lock run described below.

Deploy booking API 1.3.4 or later first (the API reads the settings only when the switch is on), then:

1. **Check the secret.** `booking-bold-api-key` has a version, and the key may create and delete shares in organization
   `142540`.
2. **Test on the test locks, before the real ones.** In a commit, set `booking_web_keys_enabled = true` and replace
   `LargeFrontDoor`, `SmallFrontDoor` and `BothFrontDoors` in `booking_web_key_env` with the Bold devices of the test locks
   and a device group of two of them. Apply it. Use your own email address as the renter and dates in the near future (a
   reservation for the daypart you are in lets you open the link right away). Reservations: request, approve and complete
   one each for `groot`, `klein` and `beide`. For each, check:
   - In the Bold portal there is one temporary user with the renter's name (first name, then the rest as last name), the
     remark `Reservering {reservation id}`, an external id `scpp-booking:{reservation id}:{6 hex characters}` and an auto-remove date, and
     **Bold sent no invitation** (the user has no e-mail address or phone number).
   - That user's auto-remove date is after the end of the rental. Check it for a reservation a few weeks ahead too (the user
     is set to `MONTH` up to 28 days and `YEAR` beyond), and read the date again after the share is added: if Bold counts it
     from the end of the share, the longer value only delays the clean-up. A rental more than a year ahead would outlive its
     user; that is the risk that remains.
   - That user has one share on the right device (the group for `beide`), starting and ending at the hours of the dayparts
     in Dutch time, with the same external id, and Bold sent no mail about it.
   - Making these users does not run into the **organization's user limit**: check that the organization has the
     `unlimitedUsers` permission, or that its plan has room for the users of the reservations of a week.
   - The mail arrives, with a link on a `boldsmartlock.com` host, and the reservation page (details) shows the same link
     and the mail as sent. The logs hold the reservation id and a status, never the link.
   - Outside the hours the link does not open the lock; inside them it does.
   - **Delete:** cancel the reservation. The share and the temporary user are gone in the portal, and the link no longer works: opening it shows
     that it is not valid, and `GET /v1/web-keys/{uuid}` in Bold's API (the uuid is the last part of the link) answers
     `404`. If the link still works after the share is deleted, do not switch the feature on: report it, as the
     decision on revoking rests on this.
   - **Edit:** complete another one, then edit its renter or dayparts: the old share is deleted before a new one is made, and
     the new link is mailed.
   - **Failure:** temporarily set `Booking__WebKeys__BothFrontDoors` to a number that is not a device group, complete a
     reservation of `beide`, and check that it completes but shows "Aanmaken mislukt" with a retry button and nothing mailed.
     Put the right number back and use the button: the existing user is reused, and the key is made and mailed.
3. **Switch on for real.** Restore the real device ids (as in the repository above), keep `booking_web_keys_enabled = true`,
   merge and apply. Delete the test reservations in the Bold portal if any are left.

Reservations that were completed before the switch show no key (`missing`); a manager can make the key on the reservation.

### Operating it

- A key that shows as failed (or revocation failed) is the manager's to handle: try again with the button, or arrange access
  in the Bold portal and revoke the share there. A mail that shows as needing review may or may not have arrived: ask the
  renter before sending it again.
- A key whose revocation has no share id on record (an issue whose answer was lost) is looked up through its saved temporary
  user. When Bold has no share under that user, or no user and no share under the reference, nothing is left to delete and the
  key counts as revoked. Several users under the reference, or a lookup that cannot be answered, stay failed, for a manager to
  check in the Bold portal; the API deletes no user it cannot tell is the right one.
- A booking call answers within 30 seconds. A slow Bold shows as a failed key, never as a failed reservation.
- Watch the booking API logs for `Bold call was not successful` (the request and Bold's answer, no key) and for
  `WebKey processing for reservation`.
- **Switching off** (`false`) stops making and revoking keys. Shares that exist stay in Bold until they end and Bold removes them
  a week later, or until someone deletes them in the portal; revoke the shares of cancelled reservations first.

## Firestore

`firestore.tf` owns the project's `(default)` Firestore database (Native mode, Standard
edition, `europe-west4`, delete protection and `prevent_destroy`). The free tier covers one
database per project, so every collection lives in this one: do not add a second database.
Its location can never be changed.

- **Access:** each API in `local.firestore_users` gets `roles/datastore.user` on the project,
  with a condition that limits it to this database. The APIs call the Firestore REST API with
  their Cloud Run account's token from the metadata server. There are no Firebase security
  rules and no keys: browsers have no access.
- **Retention:** Firestore deletes a document in a collection listed in
  `local.firestore_ttl_collections` once its `expiresAt` timestamp has passed, usually within
  a day. The API that writes the document sets `expiresAt`. Indexing is off for that field.

The collections in use, and who writes them:

| Collection | Written by | Holds | Expires |
| --- | --- | --- | --- |
| `access-requests`, `access-request-board-notifications` | `access-api` | Lock access requests and their board notifications | `expiresAt` |
| `booking-requests` | `booking-api` | One document per booking request, with its history | `expiresAt`: end of the rental day plus three months |
| `booking-slots` | `booking-api` | One document per daypart that an approved or completed booking holds, `{yyyy-MM-dd}-{daypart}` | `expiresAt`: the same as its booking |

`booking-slots` is the lock that makes a daypart bookable once: the document is created with
"must not exist", so a second booking of the same daypart fails. `booking-api` 1.0.5 and later
need `Booking__Firestore__ProjectId` (set in `apis.tf`) and do not start without it, so
**apply Terraform before the new image is deployed**: first the `booking-slots` TTL field and
the setting, then merge. Merging first fails the deploy only, because the running revision
keeps serving until a revision with the setting is healthy.

Firestore access is set in `firestore.tf`, not in `modules/cloud-run-api`. To let another API
use the database, add its key to `local.firestore_users`; to have a new collection expire, add
it to `local.firestore_ttl_collections`.

The Terraform identities need these project roles, granted outside Terraform:

| Identity | Role | Why |
| --- | --- | --- |
| `terraform-apply` | `roles/datastore.owner` | Create the database and TTL fields |
| `terraform-apply` | `roles/resourcemanager.projectIamAdmin`, with condition `grant-datastore-user-only`: `api.getAttribute('iam.googleapis.com/modifiedGrantsByRole', []).hasOnly(['roles/datastore.user', 'roles/telemetry.tracesWriter', 'roles/serviceusage.serviceUsageConsumer'])` | Grant the APIs Firestore and trace access, and no other project role. **Widen the existing condition before applying the telemetry change**, or the grant is refused. |
| `terraform-plan` | `roles/datastore.viewer`, `roles/browser` | Read the database, TTL fields and project IAM policy |

Before the first apply, `gcloud firestore databases list --project websites-514515` must
show no database; otherwise import it instead of creating one, or the free tier stays with
the existing database. After the apply, check the database and its TTL fields:

```sh
gcloud firestore databases describe --database="(default)" --project=websites-514515
gcloud firestore fields ttls list --database="(default)" --project=websites-514515
```


## Tracing

`telemetry.tf` turns on Cloud Trace for every API in `local.apis`:

- **APIs:** `telemetry.googleapis.com` and `cloudtrace.googleapis.com` are enabled in `project.tf`.
- **Access:** each API's runtime account gets `roles/serviceusage.serviceUsageConsumer` (the Telemetry API checks
  `serviceusage.services.use` on the quota project, here the project itself) and `roles/telemetry.tracesWriter`, which only allows writing
  traces. The API sends its OpenTelemetry spans to `https://telemetry.googleapis.com/v1/traces` (OTLP over
  HTTP) with the account's token from the metadata server; there are no keys.
- **Settings:** every service gets `Telemetry__Enabled=true` and `Telemetry__ProjectId` from
  `local.telemetry_env`. Without them an API exports nothing (local development, tests).
- **Cost:** Cloud Trace is free for the first 2.5 million spans a month, then $0.20 per million. An API
  adds about one span per request and one per outgoing call.
- **Reading traces:** the console needs `roles/cloudtrace.user` on the person's own account, which
  Terraform does not grant. A response's `trace.traceId` (or `X-Trace-Id`) is the trace to search for.
- **Delivery:** Cloud Run bills by request, so an instance's CPU is throttled between requests and spans can
  arrive a little late. The API flushes its spans when it shuts down.

After the apply, send a request to an API and look for its `X-Trace-Id` in Trace Explorer; it should show
within a minute or two.

## Gmail OAuth secrets

Terraform owns the `booking-gmail-oauth` and `contact-gmail-oauth` secret containers
in `websites-514515`, with replicas in `europe-west4` and `prevent_destroy` enabled.
Credential values are uploaded by an operator; Terraform never reads or manages
secret versions. Mailbox creation and OAuth consent are also operator tasks.

Populate a new secret with an enabled credential version before attaching it to
Cloud Run. An empty container cannot satisfy a runtime reference to `latest`.
Each API uses its own credential secret, even when two of them authorize the same mailbox (access and booking both send as
`noreply@blokhutdewildert.nl`).

The contact Cloud Run service uses `ContactEmail__FoundationFrom=noreply@blokhutdewildert.nl`,
`ContactEmail__AssociationFrom=noreply@scpp.nl`,
`ContactEmail__FoundationTo=bestuur@blokhutdewildert.nl`,
`ContactEmail__AssociationTo=info@scpp.nl`, and
`CONTACT_GMAIL_OAUTH_JSON`, a secret environment reference to
`contact-gmail-oauth:latest`. The shared module grants secret-specific
`roles/secretmanager.secretAccessor` access to
`contact-api-runtime@websites-514515.iam.gserviceaccount.com`.
The credential belongs to `noreply@scpp.nl`; `noreply@blokhutdewildert.nl` must be a verified "Send mail as" alias of it,
otherwise Gmail sends foundation mails from `noreply@scpp.nl` without an error. Contact API 1.0.8 needs the two `*From`
settings and no longer reads `ContactEmail__From`: **apply Terraform before deploying 1.0.8**. `ContactEmail__From` stays in
`production/apis.tf` for the running image and is removed in a follow-up once 1.0.8 is live.
The contact application uses these settings to send verified submissions through
Gmail before returning HTTP 204 and logging its normalized receipt.

### Access API e-mail

The `access-gmail-oauth` secret container belongs to the access API (decision mail to requesters, a
mail to the board for every new request), which sends as `noreply@blokhutdewildert.nl`. The container
was first created by hand with gcloud and has an enabled version, so `production/imports.tf` adopts it
instead of creating it. After the first apply that file has done its job: delete it, as was done for
the first import. `apis.tf` gives the access API `AccessEmail__From`, `AccessEmail__ReplyTo`,
`AccessEmail__BoardTo` and `AccessEmail__ManageUrl`, and `ACCESS_GMAIL_OAUTH_JSON`, a secret
reference to `access-gmail-oauth:latest` (the module grants the runtime account access to just that
secret).

Rollout: **apply Terraform before deploying access API 1.0.1.** The host does not start without these
settings, so a revision that goes out first fails its startup check and Cloud Run keeps serving the
previous one. The first plan shows the import and the access-api environment change, nothing else.
Details of the mail are in the [access API guide](../src/foundation/access-api/README.md#e-mail).

For contact, use a separate OAuth client in the existing Workspace Internal app,
authorized as `noreply@scpp.nl` with only the `gmail.send` scope, following the
[contact rollout guide](../src/shared/contact-api/README.md#gmail-configuration-and-rollout).
Upload the protected JSON file with the operator's Google Cloud account:

```powershell
$contactCredentialFile = "C:\secure\contact-gmail-oauth.json"
gcloud secrets versions add contact-gmail-oauth --project=websites-514515 --data-file="$contactCredentialFile"
gcloud secrets versions list contact-gmail-oauth --project=websites-514515 --filter="state=ENABLED" --format="table(name,state,createTime)"
```

The file must contain `client_id`, `client_secret` and `refresh_token`.
Do not use gcloud ADC login to authorize the mailbox: it requests additional
Cloud scopes. Credential values stay outside Git, GitHub Actions and Terraform state.

To rotate credentials, upload a new version and deploy a new Cloud Run revision
through CI so every new instance loads the updated value. Environment references
to `latest` are resolved at instance startup; adding a version does not refresh
already running instances. An unchanged Terraform apply does not force a revision.
Verify the new revision before disabling an older version.

### Access API smart locks (Bold)

Approving an access request gives the requester a Bold share on each lock they asked for. The access API
reads its Bold API key from the `access-bold-api-key` secret container, which Terraform creates empty
(`production/access-bold.tf`, replica in `europe-west4`, `prevent_destroy`). The key is **not** a GitHub
secret and Terraform never sees its value. `apis.tf` gives the access API `ACCESS_BOLD_API_KEY_JSON`, a
secret reference to `access-bold-api-key:latest`, plus the Bold organization (`Bold__OrganizationId`) and
the device of each lock (`Bold__Devices__<lock>`).

Rollout, in this order. An empty container cannot satisfy a Cloud Run reference to `latest`, and the access
API host does not start without the key, so the container and the key come first, in their own change:

1. Merge the change that creates the container (`access-bold.tf` only) and approve its apply in the
   `infrastructure` environment.
2. Upload the key. The file holds `{"key_id": "...", "secret": "..."}`, the two halves of the Bold API key.
   Delete the file afterwards:

   ```powershell
   $boldKeyFile = "C:\secure\access-bold-api-key.json"
   gcloud secrets versions add access-bold-api-key --project=websites-514515 --data-file="$boldKeyFile"
   gcloud secrets versions list access-bold-api-key --project=websites-514515 --filter="state=ENABLED" --format="table(name,state,createTime)"
   Remove-Item $boldKeyFile
   ```

3. Merge the change that wires it in. CI plans the access-api environment and secret reference (check the plan
   shows only that) and, after your approval, applies it; the same merge deploys access API 1.0.7 and then the
   foundation site 1.0.6, which needs that API. The apply and the deploy are not ordered. A deploy that
   finishes first fails its startup check (the Bold settings are missing) and Cloud Run keeps the previous
   revision: approve the apply, then re-run the deploy. An apply that finishes first only adds settings
   to the service, which still runs the old image.

Before step 3, check the key with read-only calls (`GET /v1/organization` answers organization 142540, and
`GET /v2/devices/{id}` succeeds for all four devices, in particular 128439). After deploying, approve a test
request for one lock, look for the share in the Bold portal, then reject the request and check the share is
gone. The flow only ever creates and deletes shares: it never creates Bold users or invitations. Details are in
the [access API guide](../src/foundation/access-api/README.md#bold-smart-locks).

## GitHub Actions flow

[The Terraform workflow](../.github/workflows/terraform.yml) runs when a pull request
into `main` or a push to `main` changes `infra/**` or the workflow itself. It can also
be started manually. CI pins Terraform to **1.17.2**.

1. Every matching run checks formatting, validates production with the backend
   disabled, and runs the module's mock-provider tests without cloud credentials.
2. For production-related changes, same-repository pull requests authenticate as
   `terraform-plan` and run a read-only plan against production. Find the plan in the job's run summary; long output is
   truncated there, with the full output in the step log. Fork pull requests still
   run all offline checks and receive a notice that the cloud plan is skipped.
3. After merging production-related changes, the apply job waits for the required
   reviewer in the **`infrastructure`** environment. **Check the PR's plan before approving**, including the commit being
   released. Approval allows the job to create a fresh production plan and apply it;
   there is no second approval between that plan and apply.
4. The approved job authenticates as `terraform-apply`, initializes the backend, and
   saves a fresh plan. If it reports no changes, the job says so and skips apply.
   Otherwise it summarizes the plan and applies that exact saved plan. A failed plan
   fails the job and never reaches apply.

Cloud jobs run only when the change touches `infra/production/**`, `infra/modules/**`,
`infra/ci/**`, or `.github/workflows/terraform.yml`. Matching workflow runs with changes
only outside these paths, including billing-only changes, run the existing offline
checks and display a skip notice; they do not request
cloud credentials or infrastructure approval. Mixed changes still plan and apply only
`infra/production`. PR comparison uses the merge base, and push comparison includes the
entire pushed commit range, including deletions and renames. If history cannot be
compared, checks fail rather than guessing. A manual run on `main` explicitly requests
the production flow even without a file diff; a manual run elsewhere skips cloud jobs.

Applies run only for pushes or manual runs on `main`. They share the
`terraform-production` concurrency group with cancellation disabled. Apply retains
normal state locking. PR plans use `-lock=false` because the read-only identity cannot
write a lock; they are previews and may become stale before merge. No PR plan files
are uploaded or reused for apply.

Authentication uses Workload Identity Federation, with no GitHub secrets:

| Job | Variables | Location |
| --- | --- | --- |
| PR plan | `TF_PLAN_WORKLOAD_IDENTITY_PROVIDER`, `TF_PLAN_SERVICE_ACCOUNT` | Repository |
| Apply | `TF_APPLY_WORKLOAD_IDENTITY_PROVIDER`, `TF_APPLY_SERVICE_ACCOUNT` | `infrastructure` environment |

The two Terraform identities have separate pools and are provisioned outside
Terraform. The existing `github` pool, `github-deployer` account, `production`
environment and `GCP_*` variables remain dedicated to API deployment. Do not use them
for Terraform. Only the plan and apply jobs can request OIDC tokens.

The initial local apply adopted the resources created by hand, and a follow-up plan
showed no changes. `production/imports.tf` was removed after that first apply; those
resources are already tracked in state. Do not repeat the adoption or recreate the
state bucket. The first CI plan should likewise show **No changes**.

Terraform-only changes are excluded from Nx application selection, including edits
to this workflow. The workflow is excluded both from `sharedGlobals` in `nx.json`
and from affected-project selection in `.nxignore`. Changing `nx.json` itself still
selects the applications; when changing shared CI inputs, check published API tags
before merging to avoid trying to overwrite an existing Docker Hub version.

## Local recovery

Use this path when CI cannot perform an authorized recovery. Install Terraform
**1.17.2**, check out the intended commit, and use an operator account with the
necessary resource and state-bucket permissions. Coordinate with pending or running
CI applies: GitHub concurrency does not serialize local commands. Keep state locking
enabled and do not use `-target`.

Run from the repository root in PowerShell. Application default credentials are
separate from `gcloud auth login`:

```powershell
gcloud auth application-default login
gcloud auth application-default set-quota-project websites-514515
terraform -chdir=infra/production init -input=false -lockfile=readonly
terraform -chdir=infra/production plan -input=false -out=recovery.tfplan
terraform -chdir=infra/production show -no-color recovery.tfplan
```

Review the saved plan before applying. Investigate unexpected replacements,
destructions, IAM changes, or service configuration changes against the intended
code and live setup. Then apply that exact plan and confirm the resulting state:

```powershell
terraform -chdir=infra/production apply -input=false recovery.tfplan
terraform -chdir=infra/production plan -input=false
Remove-Item infra/production/recovery.tfplan
```

The follow-up plan should report no changes. Check that the APIs still answer at
`https://contact-api-979979719406.europe-west4.run.app/` (`Contact API`),
`https://booking-api-979979719406.europe-west4.run.app/` (`Booking API`),
`https://auth-api-979979719406.europe-west4.run.app/` (`Auth API`) and
`https://access-api-979979719406.europe-west4.run.app/` (`Access API`).

## Auth API secrets

`auth.tf` owns the `auth-google-client-secret` and `auth-session-keys` secret containers
(europe-west4, `prevent_destroy`), like the Gmail secrets above. Values are uploaded by an
operator (see `src/foundation/auth-api/README.md`) and never enter Terraform state. The
`auth-api` service is added to `local.apis` only after those secrets hold enabled versions
and the Google OAuth client ID is known; the guide has the exact entry. The auth API has no
Turnstile widget, so its entry leaves out `secret_id`, `secret_env_var` and
`turnstile_allowed_hostnames`, which the module treats as optional (all three or none).

The change that made the Turnstile secret optional re-addressed the existing resources of
every API with `moved` blocks (`google_secret_manager_secret.turnstile` and
`google_secret_manager_secret_iam_member.runtime_reads` gained an index `[0]`). The plan
for that change must show only those moves for `contact-api` and `booking-api`, with no
destroy or replacement of a secret container; stop and investigate otherwise.

## Access API and token signing keys

`auth.tf` also owns the `auth-token-signing-keys` secret container (`prevent_destroy`). It holds
the P-256 key ring (`AUTH_TOKEN_SIGNING_KEYS`) with which the auth API signs the bearer tokens
that the access API validates (see the
[auth API guide](../src/foundation/auth-api/README.md#tokens-for-other-apis)). Like the other
secrets, its value is uploaded by an operator and never enters Terraform state.

`access-api` is an entry in `local.apis` (no Turnstile, placeholder image until CI deploys the
first one) and is in `local.firestore_users`, because it stores the requests in the
`access-requests` collection (0.0.2 onwards; `expiresAt` is covered by the TTL policy in
`firestore.tf`). Its settings are `Access__Auth__Issuer` (the auth API origin),
`Access__Auth__Audience` (the gateway origin), `Access__ManagePermission`
(`access-requests.manage`) and `Access__Firestore__ProjectId` (the project of the one Firestore
database; the API does not start without it, so apply Terraform before deploying 0.0.2). The auth
API gets `Auth__Tokens__Audience` and the secret.

`apis.tf` gives `access-requests.manage` to members of either Workspace group,
`stichting@scpp.nl` or `bestuur@blokhutdewildert.nl` (`Auth__Permissions__0__*`). Each group
must exist in Workspace and carry the Security label to grant the permission.
The auth API checks every configured group when signing in and when it refreshes permissions.
If Cloud Identity denies a group read or the lookup exceeds a traversal limit, the API fails
closed with `503`. This can block sign-in even for users outside the affected group.

The access API sends new-request notifications to `bestuur@blokhutdewildert.nl`
(`AccessEmail__BoardTo`) and uses the same address for replies to decision emails
(`AccessEmail__ReplyTo`). Check that the group accepts posts from
`noreply@blokhutdewildert.nl` (access requests, reservations and foundation contact submissions), `noreply@scpp.nl`
(association contact submissions), and requesters replying to decisions.

Rollout, in this order (the auth API 0.0.5 does not start without the key ring):

1. **Secret container.** Apply the change that adds `auth-token-signing-keys`. The plan shows
   one new resource and no destroy.
2. **Operator steps.**
   - Generate the key ring and upload it: `gcloud secrets versions add auth-token-signing-keys --data-file=-`
     (generation is described in the auth API guide; do not echo the key).
   - Create the **public** Docker Hub repository `scppnl/access-api` and make sure the
     `DOCKER_HUB_KEY` token covers it.
   - Verify that both configured Workspace groups carry the Security label and contain the intended managers.
   - Confirm the auth API's service account can read group memberships (Groups Reader). Since 1.1.6
     the access API's service account needs the same role, see
     [Roll out the access policy](#roll-out-the-access-policy).
3. **Services.** Apply the `apis.tf` and `firestore.tf` changes. The `access-api` service now
   exists with the placeholder image, and the auth API revision gets the new settings, the
   permission and the secret. The running auth API 0.0.4 ignores them.
4. **Application.** Merge the code. CI publishes `scppnl/auth-api:0.0.5` and
   `scppnl/access-api:0.0.1`, deploys both, and deploys the gateway. Merging this before step 3
   fails only the deploy jobs, because CI never creates services.

### Roll out the new management group

1. In Google Workspace, confirm that `bestuur@blokhutdewildert.nl` has the Security label and
   that joining is by invitation only. Restrict membership management, including adding and
   inviting members, to group owners and Workspace admins. Check nested groups too, since their members
   inherit management access. Verify the posting permissions separately for both application
   senders and for requesters replying to decisions.
2. Before applying the Terraform change, an operator with impersonation access can use
   IAM Credentials `generateAccessToken` to obtain a short-lived token for
   `auth_api_runtime_service_account` with the scope
   `https://www.googleapis.com/auth/cloud-identity.groups.readonly`. Use the Cloud Identity
   API to run `groups.lookup` by email, `groups.get` by resource name, and `memberships.list`
   with `view=FULL` and `pageSize=200` for `bestuur` and each nested group. Follow every next
   page token and repeat for memberships of type `GROUP`. Check the 10-page limit for each
   group, the 25-group limit per configured root including that root, and the maximum nesting
   depth of five. Record the result in the rollout checklist without including the token or
   membership lists.
3. Confirm that the auth API revision with the per-group limit is serving production traffic
   before Terraform adds `bestuur` to `Auth__Permissions__0__Groups__1`. If both workflows would
   start automatically on the same merge, land and deploy the auth API fix separately first.
4. After the new configuration is serving traffic, sign in with a fresh session as a user
   in neither group. Confirm sign-in and token issuance succeed and `GET /access/requests`
   returns `403`. Confirm that a `bestuur`-only member and a `stichting`-only member can each
   sign in and load the request list.

### Roll out the access policy

The access API (1.1.6 and later) stores the rules of the site's Toegangsbeleid page and enforces them
(see [Toegangsbeleid](../src/foundation/access-api/README.md#toegangsbeleid)). For a category that
approves automatically it asks Cloud Identity, with its own runtime account, whether the requester is
in one of the rule's groups. Terraform creates nothing new for this: the account, the Cloud Identity
API and the Firestore access exist already, and the only change is an output with the account's address.

In this order:

1. **Deploy.** Merge the Terraform change and approve its apply, which adds the output. Then merge the
   code: CI deploys the auth API, the access API and the foundation site. This is safe without the next
   steps: every category starts without a rule, so every request still goes to a manager.
2. **Role.** In the Admin console (Account > Admin roles), a Workspace super admin assigns **Groups
   Reader** to the account in the `access_api_runtime_service_account` output
   (`terraform -chdir=infra/production output access_api_runtime_service_account`). Without the role,
   saving a rule with mode `auto` is refused and nothing is approved automatically: requests go to a
   manager as before.
3. **Groups.** Give every group that a rule will name the **Security** label, and restrict who can add
   members (including inviting them, and joining on one's own) to group owners and Workspace admins:
   whoever can add a member can give that person automatic access to the building. Check nested groups
   too, since their members count. The Security label cannot be removed from a group again, so choose
   the groups first.
4. **First rule.** On `/beheer/toegangsaanvragen?weergave=beleid`, save one category's rule. A refused
   group is listed with its reason: it does not exist, lacks the Security label, or cannot be read
   (check the address and step 2). A new role assignment can take a while to apply.
5. **Check.** Submit a request that fits the rule as a member of one of its groups. It is approved at
   once, the requester is mailed, the board is told that nothing needs doing, and the share shows in
   the Bold portal. Then withdraw it on the request page and check that the share is gone. A request
   that stays pending has a reason code in the access API's log (never an address or group name).

## Booking API management

Managing reservations (`/beheer/reserveringen`) uses the same bearer tokens as the access API, and
a permission of its own, `bookings.manage`.

- **Booking API settings** (`apis.tf`): `Booking__Auth__Issuer` (the auth API origin),
  `Booking__Auth__Audience` (the gateway origin, which must equal the auth API's
  `Auth__Tokens__Audience`), `Booking__ManagePermission` (`bookings.manage`) and
  `BookingEmail__ManageUrl` (the page the mail to the rental team links to). The API does not start
  without the issuer and the audience.
- **Auth API:** `Auth__Permissions__1__*` gives `bookings.manage` to the same two Workspace groups
  as `access-requests.manage`, `stichting@scpp.nl` and `bestuur@blokhutdewildert.nl`. A rental team
  can take over later: replace `Auth__Permissions__1__Groups__n` with its group and nothing else
  changes. The groups follow the rules of [the access API](#access-api-and-token-signing-keys): each
  must exist and carry the Security label, and a failed group lookup fails sign-in closed with `503`.
  Every extra group adds a lookup to each sign-in and refresh.

Rollout, in this order:

1. **Terraform.** Apply the `apis.tf` change before the images are deployed. The booking API
   revision gets the new settings, which the running image ignores, and the auth API revision gets
   the permission, which the running image already understands (it only lists permissions).
2. **Application.** Merge the code. CI publishes and deploys the booking API, the auth API and the
   foundation site. Merging first fails the new booking API at startup (`Booking:Auth:Issuer` is
   missing) and the deploy of it fails; the running revision stays.
3. **Check.** Sign in as a member of either group: `GET /auth/session` lists `bookings.manage`, and
   `/beheer` links *Reserveringen*. Sign in as someone in neither group: the booking management
   routes answer `403`.

## Auth domain mapping

`auth.tf` maps `auth.blokhutdewildert.nl` to the `auth-api` service (`prevent_destroy`). The
auth API must be on the same site as the foundation website, or the session cookie is not
sent on the frontend's `fetch` (`run.app` is on the Public Suffix List). `apis.tf` sets
`Auth__ApiOrigin` to this host and `Auth__FrontendOrigin` to `https://blokhutdewildert.nl`.
Do not change those origins until the mapping serves HTTPS and its redirect URI is registered
in the Google client.

Operator steps, in this order:

1. **Verify the domain.** In Google Search Console add a *Domain* property for
   `blokhutdewildert.nl` and verify it with the TXT record in Cloudflare DNS.
2. **Make the applier an owner.** In that property add the `terraform-apply` service account
   (the `TF_APPLY_SERVICE_ACCOUNT` variable) as an **Owner**. Cloud Run refuses to create a
   mapping for anyone who is not a verified owner. The identity also needs permission to
   create domain mappings (for example `roles/run.admin`), and `terraform-plan` needs
   `roles/run.viewer` to read them. Both identities are provisioned outside Terraform.
3. **Merge and approve the apply.** The plan must show exactly one resource to add,
   `google_cloud_run_domain_mapping.auth`, and no other change.
4. **Create the DNS record.** `terraform output auth_domain_records` lists it: a `CNAME` for
   `auth` to `ghs.googlehosted.com.`. Add it in Cloudflare as **DNS only** (grey cloud). A
   proxied record stops Google from issuing the certificate.
5. **Wait for the certificate**, which can take up to an hour:

   ```sh
   gcloud beta run domain-mappings describe --domain=auth.blokhutdewildert.nl --region=europe-west4 --project=websites-514515
   ```

   until the conditions `Ready` and `CertificateProvisioned` are `True`.
6. **Check:** `curl -i https://auth.blokhutdewildert.nl/` answers `200` with `Auth API`.

The Google client also needs the redirect URI `https://auth.blokhutdewildert.nl/auth/google/callback`
(see the [auth API guide](../src/foundation/auth-api/README.md#google-client-setup-administrator-once)).
If the plan shows a change only in server-added `metadata` annotations, add them to
the resource's `ignore_changes`.

## Everyday changes

Edit the code, run the offline checks below, and open a pull request. Review its plan,
merge, and approve the `infrastructure` job to apply.

- **Add or remove a frontend origin or Turnstile hostname:** edit `cors_allowed_origins`
  and `turnstile_allowed_hostnames` for that API in `production/apis.tf`. Keep the two
  lists in step: a form needs both its origin and its hostname.
  Applying creates a new Cloud Run revision with the same image CI last deployed.
- **Rotate a Turnstile secret key:** add a new secret version (see
  `src/shared/contact-api/README.md`), then deploy or apply again, because `latest` is
  only read when a revision starts. Terraform is not involved.
- **Scaling or timeout:** the module's `min_instances`, `max_instances` and
  `timeout_seconds` inputs.
- **Add an API:** add an entry to `local.apis` in `production/apis.tf` (omit the Turnstile
  keys for an API without a widget; add it to `local.firestore_users` if it uses Firestore), apply, add the
  secret value, and grant nothing by hand: the module creates the runtime account, the
  secret, public access and the deploy account's rights. Then deploy it from CI.
  Add `Dockerfile`/publish wiring as for the existing APIs.
- **GitHub environment variables:** `terraform -chdir=infra/production output` prints the
  values for `GCP_WORKLOAD_IDENTITY_PROVIDER` and `GCP_SERVICE_ACCOUNT`.

## Checks

Formatting and offline checks need no Google Cloud access:

```powershell
terraform fmt -check -recursive infra
```

```powershell
terraform -chdir=infra/production init -backend=false
```

```powershell
terraform -chdir=infra/production validate
```

The module has tests that run against a mock provider (environment variable rendering,
runtime account naming, validation of CORS origins and hostnames):

```powershell
terraform -chdir=infra/modules/cloud-run-api init -backend=false
```

```powershell
terraform -chdir=infra/modules/cloud-run-api test
```

`production/.terraform.lock.hcl` pins the Google provider and is committed, with checksums
for Windows, Linux and macOS (arm64). Upgrade it with
`terraform -chdir=infra/production init -upgrade`, then re-run
`terraform -chdir=infra/production providers lock -platform=windows_amd64 -platform=linux_amd64 -platform=darwin_arm64`.

## Safety

- Both Cloud Run services have deletion protection, and the secrets and the state bucket
  have `prevent_destroy`. Removing them takes a deliberate edit of the code.
- The state bucket is private, versioned, and keeps the last 20 noncurrent versions.
  If the state is damaged, restore an earlier version of
  `gs://websites-514515-tfstate/production/default.tfstate`.
- Never commit `*.tfstate` or `*.tfvars`; `infra/.gitignore` excludes them.
- Terraform CI uses its dedicated plan/apply identities with the preconfigured
  permissions. The API deploy account is not a Terraform identity. If a required
  permission is missing, stop and report it; do not widen access from the pipeline.
