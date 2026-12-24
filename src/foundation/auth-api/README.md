# Foundation auth API

The .NET 10 Native AOT API behind the foundation website's **Inloggen met Google**
button. Google Workspace is the only identity provider; there are no local accounts. It
runs the OAuth authorization code flow with PKCE, validates the Google ID token on the
server, applies the domain rules and issues a short-lived session cookie. The API is for
the foundation site only (`blokhutdewildert.nl`); the association site is not a client.

## Endpoints

All paths are lowercase with no `/api` segment. `AUTH_API_BASE_URL` (frontend) is the
HTTPS origin of this API with no path.

**Response envelope.** `GET /auth/session`, `DELETE /auth/session` and `POST /auth/token`, and
every error from the API (including framework errors such as an unknown path), answer with the
shared envelope `{"data": …, "error": null, "trace": {"traceId": "…"}}`. In the table below,
the JSON shown for a `200` is the `data` value, and a `200` without a body (sign-out) has
`"data": null`. Every error has `"data": null` and `"error": {"status", "code", "message"}`
(for example `401` `unauthorized`, `403` `forbidden`, `503` `unavailable`). `trace.traceId` is the
W3C trace id of the request and is also sent as `X-Trace-Id`, which CORS exposes to the
frontend. The envelope is not used by `GET /` (smoke text), `GET /auth/jwks` (an RFC 7517 document
read by the other APIs) or the two browser redirects `/auth/google` and `/auth/google/callback`
(including the callback's text `503`); they only get the `X-Trace-Id` header. See the
[api-hosting README](../../shared/api-hosting/README.md) for the full contract and the
tracing setup (`Telemetry:*` settings).

| Method and path | Result | Status |
| --- | --- | --- |
| `GET /` | plain text `Auth API` (deployment smoke check) | 200 |
| `GET /auth/google` | sets the flow cookie, redirects to Google | 302 |
| `GET /auth/google?prompt=select_account` | same, forcing Google's account picker. No other `prompt` value, and nothing else from the query, is forwarded | 302 |
| `GET /auth/google?return=/toegang-aanvragen` | same, and a successful sign-in lands on that page of the frontend instead of `Auth:PostSignInPath`. Only the whitelisted pages listed below are accepted; any other value is ignored. It can be combined with `prompt=select_account` | 302 |
| `GET /auth/google` on a host other than `Auth:ApiOrigin` | redirects to `Auth:ApiOrigin/auth/google`, because the flow cookie is host-only. An accepted `return` and `prompt=select_account` are carried over | 302 |
| `GET /auth/google/callback` | success: session cookie, redirect to `Auth:FrontendOrigin` + the accepted `return` page, or `Auth:PostSignInPath` without one | 302 |
| | wrong domain, unverified email, or not on `Auth:AllowedEmails`: redirect to `/inloggen/geen-toegang` | 302 |
| | invalid, missing or expired flow cookie, state mismatch, Google `error` (such as cancel), rejected code or invalid ID token: redirect to `/inloggen` | 302 |
| | Google unreachable, timed out or answering unusably, including the group lookup when permissions are configured | 503 |
| `GET /auth/session` | `{"email":"…","name":"…","expiresAt":"…","permissions":["…"]}` for a valid session; `name` is `null` when Google sent none; `permissions` is `[]` when none apply (see [Permissions](#permissions)) | 200 |
| | no, invalid or expired session, or an account that is no longer allowed | 401 |
| | the user's groups could not be looked up (only when permissions are configured) | 503 |
| `DELETE /auth/session` | signs out: deletes the session cookie, also when there is none (an empty envelope) | 200 |
| | `Origin` missing or not `Auth:FrontendOrigin` | 403 |
| `POST /auth/token` | `{"accessToken":"…","expiresAt":"…"}`: a bearer token for the APIs behind the gateway (see [Tokens for other APIs](#tokens-for-other-apis)) | 200 |
| | no, invalid or expired session, or an account that is no longer allowed | 401 |
| | `Origin` missing or not `Auth:FrontendOrigin` | 403 |
| | the user's groups could not be looked up (only when permissions are configured) | 503 |
| `GET /auth/jwks` | the public keys that verify access tokens (a JSON Web Key Set) | 200 |

The no-access redirect never carries the email: the frontend page does not show which
account was used. The only return parameter is `return`, and it is not a URL: it must equal,
exactly and case-sensitively, one of the pages in the whitelist `AuthSettings.ReturnPages`. These
are all the current pages of the foundation site except the sign-in pages (returning to them would
only loop) and the 404 page:

`/`, `/gebouw`, `/ligging`, `/tarieven`, `/reserveren`, `/contact`, `/toegang-aanvragen`,
`/beheer`, `/beheer/toegangsaanvragen`, `/beheer/toegangsbeleid` and `/beheer/reserveringen`.

One access request of the manager page is also accepted, so a link to it survives signing in:
`/beheer/toegangsaanvragen/` directly followed by exactly 20 ASCII letters and digits (the shape of
an access request id). The id is matched character by character, so a query, fragment, extra
slash, dot, percent escape or other character is not accepted.

One reservation of the manager page is accepted in the same way: `/beheer/reserveringen/` directly
followed by a lowercase UUID (`8-4-4-4-12` hexadecimal digits with hyphens, the shape of a
reservation id). Uppercase digits, braces, a missing or moved hyphen and anything after the id are
not accepted.

Anything else, such as an absolute or protocol-relative URL, another path, a different case or a
trailing slash, a repeated parameter or an empty value, is ignored without an error and the
visitor lands on `Auth:PostSignInPath`. The accepted page is kept in the encrypted flow cookie,
checked against the whitelist again at the callback, and never sent to Google. The redirect is
always `Auth:FrontendOrigin` plus that path. A new page of the site is added to the whitelist
together with the frontend's `RETURN_PATHS` (`src/apps/frontpage-foundation/src/app/auth/return-paths.ts`):
a frontend test checks that the list matches the site's routes and `eng/return-pages.test.mjs`
checks that the two lists are the same, so CI fails until both are updated. Every redirect target
and the OAuth `redirect_uri` come from configuration or that whitelist on the configured frontend
origin. Responses under `/auth` are `Cache-Control: no-store`;
the callback also sends `Referrer-Policy: no-referrer`.

Sessions last eight hours, and signing in again (**Ander account kiezen**) replaces the
session. `DELETE /auth/session` signs out: it requires the `Origin` header to equal
`Auth:FrontendOrigin` (so another site cannot sign a visitor out) and browsers preflight it
because `DELETE` is not a simple CORS method. Sessions are stateless, so signing out removes
the cookie from that browser only: a copy of the cookie value stays valid until it expires.
The foundation site's `/inloggen` page uses both session endpoints to show as whom you are signed in.

## Sign-in and validation

1. `GET /auth/google` creates 32-byte random `state`, `nonce` and PKCE verifier, stores
   them in the encrypted flow cookie (10 minutes) and redirects to Google with
   `scope=openid email profile`, `code_challenge_method=S256` and the hint `hd=*`. The hint is not
   a check: Google's `hd` request parameter accepts one domain, so the server validates.
2. The callback requires the flow cookie and a `state` equal to the stored one
   (fixed-time comparison), then exchanges `code` with the client secret and PKCE
   verifier. The state is checked before anything else in the query. Without a matching
   flow, the request is sent to `/inloggen` and **no cookie is set or deleted**: another
   site can send a visitor to the callback (`SameSite=Lax` cookies travel on top-level
   navigations), and that must neither sign them out nor abort a sign-in in progress. After
   a matching state, the flow cookie is always cleared, and so is the session on any failure.
3. The ID token must have an RS256 signature from Google's cached JWKS (a refresh is
   requested once for an unknown key id), issuer `https://accounts.google.com` or
   `accounts.google.com`, audience equal to the client ID (and `azp`, when present), a
   valid `exp` and `iat` (one minute of clock skew), and the stored `nonce`.
4. `email_verified` must be true.
5. The `hd` claim **and** the email domain must each exactly equal an entry of
   `Auth:AllowedDomains`: ASCII only, a case-insensitive ordinal comparison, an email with
   exactly one `@`, and no suffix matching (`x.scpp.nl`, `evilscpp.nl` and look-alikes with
   non-ASCII letters fail). A
   Workspace with secondary domains reports its primary domain in `hd`, so the two values
   are checked separately, not against each other.
6. When `Auth:AllowedEmails` is not empty, the email must be listed (case-insensitive).

`GET /auth/session` repeats steps 5 and 6 on the stored values, so removing an address
from the allow-list ends its sessions at the next revision.

Failures log one event, `Google sign-in finished with {Outcome}`, where the outcome is
`Success`, `WrongDomain`, `NotAuthorized`, `EmailUnverified`, `InvalidState`,
`Cancelled`, `CodeRejected`, `InvalidToken` or `ProviderUnavailable`. Provider failures also log a
`FailureCategory` (network, timeout, provider error or invalid response). Codes, tokens,
secrets, state, nonces, cookies, names and email addresses are never logged by the API, and its
request logs record the path without its query string. That covers the API's own logs:
Cloud Run's platform request log records the full URL, including the callback's `code` and
`state`. They are single use and bound to the PKCE verifier and the browser's flow cookie,
so they are not usable on their own, but keep access to those logs limited.

## Permissions

Pages need different permissions, and a permission comes from membership of a Google Workspace
**security group**. Google's ID token has no groups claim, so the API asks the Cloud Identity
Groups API whether the signed-in user is a member of each configured group, directly or through
nested groups. For every group in `Auth:Permissions` it calls `groups:lookup` (address to resource
name), `groups.get` (the labels) and `memberships.list` (the members, following nested groups and
paging). These calls work on every Workspace edition; `searchTransitiveGroups` does not and is not
used. The lookup is the shared [Google groups library](../../shared/google-groups/README.md)
(`AddGoogleGroups()`), which the access API uses too. Only configured groups that carry Workspace's
**Security** label count: adding someone to an ordinary mailing list can never grant access. Create dedicated
groups such as `website-bookings@scpp.nl`, mark them as security groups and switch off email
delivery.

`Auth:Permissions` maps permissions to groups:

```
Auth__Permissions__0__Name      = bookings.manage
Auth__Permissions__0__Groups__0 = website-bookings@scpp.nl
Auth__Permissions__1__Name      = contact.read
Auth__Permissions__1__Groups__0 = website-bookings@scpp.nl
Auth__Permissions__1__Groups__1 = website-contact@scpp.nl
```

A name is lowercase letters, digits and hyphens in dot-separated segments and appears once.
A group is an address on one of `Auth:AllowedDomains`. Invalid values stop the host at startup. A
configured group that does not exist in Workspace, or that lacks the Security label, grants
nothing (it does not stop the host). The groups nested in it need no label. Each configured group
has its own limit of 25 groups, including the root. A lookup fails closed with `503` if it exceeds
that limit, reads more than 10 pages of members in any group, or encounters nesting more than
five levels deep.
Without any entry the API never calls Google and every session has `permissions: []`.

- **Sign-in** looks the groups up and fails closed: if Google or the lookup is unavailable, the
  callback answers `503` and no session is issued.
- **`GET /auth/session`** returns the user's permissions, sorted by name. The groups are
  remembered in memory for 10 minutes per instance, so a removal from a group takes effect
  within 10 minutes, not after the 8-hour session. A lookup that fails is never remembered and
  never answered from stale data: the request gets `503`. A new sign-in always asks Google again.
- The permissions are not stored in the session cookie.
- The frontend can use `permissions` to hide links, but that is not protection. Every API that
  serves a protected page's data must enforce the permission itself.
- Logs hold the failure category, the Google call that failed (`GoogleOperation`), its HTTP status
  and Google's status word (`GoogleStatus`, `GoogleErrorStatus`, for example `403` and
  `PERMISSION_DENIED`): never the email address, group names, response bodies or tokens. A `403`
  on `GroupsLookup` usually means the service account does not have the Groups Reader role yet.

### One-time setup (administrator)

No new OAuth client or consent-screen scope is needed: sign-in keeps `openid email profile`.
The API reads groups as its own Cloud Run service account, whose token comes from the metadata
server with the scope `https://www.googleapis.com/auth/cloud-identity.groups.readonly`. There
is no key file and no domain-wide delegation.

1. Terraform enables `cloudidentity.googleapis.com` (`infra/production/project.tf`).
2. A Workspace super admin assigns the **Groups Reader** admin role to the service account in
   the Admin console under Account > Admin roles > Groups Reader > Assign service accounts.
   The address is the Terraform output `auth_api_runtime_service_account`.
3. Create the security groups, then add the `Auth__Permissions__*` values to the auth API entry
   in `infra/production/apis.tf` together with the first page that needs them.

Locally there is no metadata server, so leave `Auth:Permissions` empty. The unit tests replace
Google's endpoints entirely.

## Tokens for other APIs

The session cookie is host-only on `Auth:ApiOrigin`, and the gateway drops `Cookie`, so an API behind
`api.blokhutdewildert.nl` can never see who is signed in. The foundation site therefore asks for a
bearer token: `POST /auth/token` with `credentials: 'include'` and no body. The answer is
`{"accessToken": "<jwt>", "expiresAt": "…"}`; the site sends the token as `Authorization: Bearer` and asks
for a new one before `expiresAt`. Only `Auth:FrontendOrigin` may call it (a missing or other `Origin` is `403`).

The token is an ES256 JWT (RFC 9068 shape). Its header has `typ: at+jwt` and the `kid` of the signing key. Its
claims are:

| Claim | Value |
| --- | --- |
| `iss` | `Auth:ApiOrigin` |
| `aud` | `Auth:Tokens:Audience`: the gateway's origin, one audience for every API behind it |
| `sub`, `email`, `name` | the Google subject, the email address, and the name when Google sent one |
| `permissions` | the user's permissions, sorted; `[]` when none apply (see [Permissions](#permissions)) |
| `iat`, `nbf`, `exp`, `jti` | issue time, the same, expiry and a random id |

A token lives at most five minutes and never outlives the session. The account rules and the permissions
are checked again for every token, so a removal from a group takes effect when the current token expires
(plus the 10-minute group cache). If the group lookup fails, the answer is `503` and no token is issued.
A token is not revocable: signing out does not invalidate one that was already handed out, which is why
the lifetime is short. The token is never logged.

An API validates a token with the public keys from `GET /auth/jwks` (`kty` `EC`, `crv` `P-256`, `alg`
`ES256`, one entry per key of the ring) and must check the signature, `alg`, `typ`, `iss`, `aud` and the
expiry, and then enforce the permission it needs from `permissions`. The access API is the first one.

The signing keys are the `AUTH_TOKEN_SIGNING_KEYS` secret:

```json
{"activeKeyId":"2026-12","keys":{"2026-12":"<base64 of a PKCS#8 P-256 private key>"}}
```

Generate a key without echoing it, for example
`openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0`,
and put it only in Secret Manager. To rotate, add a new key, make it active, keep the old one, deploy a new
revision and remove the old key after the tokens it signed have expired (a few minutes later); consumers
refresh the JWKS when they meet an unknown `kid`. Every key of the ring is published, so never list a key
you do not want to keep trusting.

## Session cookies

Both cookies are host-only (`__Host-` prefix, Secure, `Path=/`, no `Domain`), HttpOnly and
`SameSite=Lax`, which is what lets the flow cookie come back on Google's top-level redirect.
Their content is encrypted with AES-256-GCM
(`base64url(version, key id, nonce, ciphertext, tag)`) and the cookie name is
authenticated, so one cookie cannot be replayed as the other.

| Cookie | Lifetime | Content |
| --- | --- | --- |
| `__Host-scpp-auth-flow` | 10 minutes | state, nonce, PKCE verifier, creation time |
| `__Host-scpp-session` | 8 hours, not sliding | subject, email, name, `hd`, issue and expiry time |

The key ring is `AUTH_SESSION_KEYS`:

```json
{"activeKeyId":"2026-11","keys":{"2026-11":"<base64 of 32 random bytes>"}}
```

New cookies use the active key; every listed key still decrypts. To rotate, add a new
key, make it active, keep the old one, deploy a new revision (`latest` is read when a
revision starts) and remove the old key after eight hours. Replacing the whole ring ends
every session. Generate a key without echoing it, for example
`openssl rand -base64 32`, and put it only in Secret Manager.

## Configuration

Settings are required at startup in every environment; the host does not start with
invalid values.

| Setting | Source | Rule |
| --- | --- | --- |
| `AUTH_GOOGLE_CLIENT_SECRET` | Secret Manager `auth-google-client-secret` | required |
| `AUTH_SESSION_KEYS` | Secret Manager `auth-session-keys` | required key ring, 32-byte keys |
| `Auth__Google__ClientId` | Cloud Run env | must end in `.apps.googleusercontent.com` |
| `Auth__ApiOrigin` | Cloud Run env | this API's HTTPS origin, no path |
| `Auth__FrontendOrigin` | Cloud Run env | the foundation site's HTTPS origin, no path |
| `Auth__PostSignInPath` | Cloud Run env | a local path, default `/`; `/beheer` once that page exists |
| `Auth__AllowedDomains__0..n` | Cloud Run env | `scpp.nl`, `blokhutdewildert.nl`; exact hostnames, no wildcards |
| `Auth__AllowedEmails__0..n` | Cloud Run env | optional; empty allows every account in the allowed domains |
| `Auth__Permissions__n__Name`, `Auth__Permissions__n__Groups__m` | Cloud Run env | optional; see [Permissions](#permissions) |
| `AUTH_TOKEN_SIGNING_KEYS` | Secret Manager `auth-token-signing-keys` | required key ring of P-256 private keys; see [Tokens for other APIs](#tokens-for-other-apis) |
| `Auth__Tokens__Audience` | Cloud Run env | the gateway's HTTPS origin, no path (`https://api.blokhutdewildert.nl`); `http://localhost:5083` in Development |
| `Cors__AllowedOrigins__0..n` | Cloud Run env | explicit origins; must include `Auth:FrontendOrigin`; no `*` |

Origins must be `https` and not loopback outside Development. `/inloggen` and
`/inloggen/geen-toegang` are fixed: they are the frontend's contract. CORS allows `GET`, `POST` and
`DELETE` with credentials for the listed origins only.

## Google client setup (administrator, once)

1. In the **De Wildert / P&P APIs** OAuth app (an **Internal** app, which only admits
   accounts of this Workspace; `blokhutdewildert.nl` is a secondary domain of `scpp.nl`),
   create a **Web application** client for sign-in. The scopes are `openid`, `email`
   and `profile` only (the name), which need no verification. Gmail scopes belong to the mailbox clients, not this one.
2. Add the authorized redirect URIs for the hosts you use:
   - `https://auth-api-979979719406.europe-west4.run.app/auth/google/callback`
   - `https://auth.blokhutdewildert.nl/auth/google/callback` (the production host; see
     [Which URL to use](#which-url-to-use))
3. Create a separate client for development with redirect URI
   `http://localhost:5082/auth/google/callback`.
4. Store the client secret and a generated key ring in Secret Manager. Use the
   operator's Google Cloud account, keep the values out of command arguments, chat,
   GitHub, images and Terraform state, and delete local files afterwards. In PowerShell:

   ```powershell
   gcloud auth login
   gcloud secrets versions add auth-google-client-secret --project=websites-514515 --data-file="C:\secure\auth-google-client-secret.txt"
   gcloud secrets versions add auth-session-keys --project=websites-514515 --data-file="C:\secure\auth-session-keys.json"
   gcloud secrets versions list auth-session-keys --project=websites-514515 --filter="state=ENABLED" --format="table(name,state,createTime)"
   ```

With an Internal app, Google itself stops accounts outside the Workspace before the
callback runs, so they see Google's error page rather than `/inloggen/geen-toegang`. The
server checks still apply and are tested on their own. The no-access page appears for
Workspace accounts that fail them: an address not on `Auth:AllowedEmails`, an unverified
email, or a domain added to the Workspace but not to `Auth:AllowedDomains`. Using an
**External** production app would send every outside account to the no-access page, but
lets anyone attempt sign-in; Internal is the recommended setting.

## Hosting and rollout

Terraform (`infra/production/auth.tf`) owns the two secret containers. The Cloud Run
service itself is added only after the OAuth client exists, because its client ID is a
configuration value. Merge in this order, so production is never asked to attach an empty
secret or to deploy to a service that does not exist:

1. **Infrastructure containers.** The Cloud Run module's Turnstile secret is now optional
   (the auth API has no Turnstile) and `auth.tf` adds the secret containers. The module's
   `moved` blocks only re-address the existing contact and booking secret resources:
   the plan of this change must show moves and the two new containers, with no destroy or
   replacement. Review the pull request's plan before approving.
2. **Operator steps** above: OAuth client, secret values, Docker Hub repository
   `scppnl/auth-api` (see the root README's publication section).
3. **Infrastructure service.** Add this entry to `local.apis` in `infra/production/apis.tf`
   with the real client ID, apply it (the first image is only a placeholder; CI replaces it):

   ```hcl
   "auth-api" = {
     additional_env = {
       Auth__Google__ClientId  = "<client id>.apps.googleusercontent.com"
       Auth__ApiOrigin         = "https://auth.blokhutdewildert.nl"
       Auth__FrontendOrigin    = "https://blokhutdewildert.nl"
       Auth__PostSignInPath    = "/"
       Auth__AllowedDomains__0 = "scpp.nl"
       Auth__AllowedDomains__1 = "blokhutdewildert.nl"
     }
     additional_secrets = {
       AUTH_GOOGLE_CLIENT_SECRET = google_secret_manager_secret.auth_google_client_secret.secret_id
       AUTH_SESSION_KEYS         = google_secret_manager_secret.auth_session_keys.secret_id
     }
     image = "us-docker.pkg.dev/cloudrun/container/hello"
     cors_allowed_origins = [
       "https://blokhutdewildert.nl",
     ]
   }
   ```

4. **Application.** Merging this component publishes `scppnl/auth-api:<Version>` and CI
   deploys the verified digest to the existing service; the smoke check expects
   `GET /` to return `Auth API`. Merging it before step 3 fails only the deployment job,
   because CI never creates services.

### Which URL to use

Production serves the API from `https://auth.blokhutdewildert.nl` and the foundation site from
`https://blokhutdewildert.nl`. They are the same site, so the `Lax` session cookie is sent on
the frontend's `fetch` and the site can read `/auth/session`. Terraform owns the Cloud Run
domain mapping (`infra/production/auth.tf`); the operator steps (Search Console ownership for
the Terraform applier, a DNS-only `auth` CNAME to `ghs.googlehosted.com` in Cloudflare,
waiting for the certificate) are in the
[infrastructure guide](../../../infra/README.md#auth-domain-mapping). A global external load
balancer with a serverless NEG is the fallback if domain mappings stop being available in
europe-west4.

- **`Auth__ApiOrigin` must stay the host that has a certificate and a registered redirect
  URI.** Change it only after `https://auth.blokhutdewildert.nl/` answers `Auth API` and
  `.../auth/google/callback` is in the Google client.
- **The `run.app` URL still works for the flow,** but it cannot serve the session to the
  frontend: `run.app` and `workers.dev` are on the Public Suffix List, so the API and the site
  would be different sites and the `Lax` cookie is not sent on a `fetch`. `SameSite=None`
  would rely on third-party cookies, which Safari and Firefox block (and Chrome can too), so
  it is not used. `GET /auth/google` on any host other than `Auth:ApiOrigin` redirects to
  `Auth:ApiOrigin`, so old `run.app` links end up on the canonical host. CI still deploys and
  smoke-checks the `run.app` URL.
- **`workers.dev` is not a client.** `Auth:FrontendOrigin` and the CORS origins are
  `https://blokhutdewildert.nl` only, so the Worker URL of the site can start a sign-in but
  cannot read the session or sign out.
- **Moving to another host** (for example back to `run.app` for a rollback) ends every
  session, because the cookies are host-only. Users sign in again.
- **`Auth__PostSignInPath`** stays `/` until a `/beheer` page exists.

### Enabling the button

After the API is deployed and a sign-in has been verified end to end, set repository
**Actions variable** `AUTH_API_BASE_URL` to the API origin (HTTPS, no path):
`https://auth.blokhutdewildert.nl` in production. A variable change starts no build: run
**CI → Run workflow → main** with **sites_only** enabled to rebuild and deploy the website.
Until then the button is disabled with an "Inloggen is tijdelijk niet beschikbaar" notice.

The build refuses a `run.app`, `workers.dev` or `pages.dev` value: those hosts are on the
Public Suffix List, so the host-only session cookie would never reach the site's `fetch` and
`/inloggen` would always say nobody is signed in, even right after a successful sign-in.

The site is prerendered, so it only learns who is signed in in the browser, from
`GET /auth/session`. The `/beheer` pages stay hidden (placeholder, no page components and no
data calls) until that answers, and a visitor who is not signed in is sent to `/inloggen`.
This hides pages, it does not protect data: every API behind them must check the session.

```powershell
gh workflow run ci.yml --repo=scppnl/website --ref=main -f sites_only=true
```

Verify, from the live site, with an allowed account (lands on the post-sign-in page, and
`/auth/session` returns the email), with **Ander account kiezen**, and with an account
outside the Workspace.

## Local development

Run the API with the development client and a local key ring injected as environment
variables, never as files in the checkout:

```sh
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/foundation/auth-api/src/Scpp.Foundation.Auth.Api -- --urls http://localhost:5082
```

with `AUTH_GOOGLE_CLIENT_SECRET`, `AUTH_SESSION_KEYS`, `AUTH_TOKEN_SIGNING_KEYS` and `Auth__Google__ClientId` set.
`appsettings.Development.json` sets the API origin `http://localhost:5082`, the frontend
`http://localhost:4200`, the post-sign-in path `/` and the allowed domains. `localhost`
on different ports is one site, so `fetch('http://localhost:5082/auth/session', { credentials: 'include' })`
works from the frontend. Cookies are always Secure: Chrome and Firefox accept them on
`http://localhost`; Safari does not, so use another browser for local sign-in.

## Tests and build quality

`npm run nx -- run auth-api:test` builds in Release, where warnings are errors, and runs
the MSTest suite. It stubs all Google endpoints (discovery, JWKS and the token endpoint),
so no credentials or network are needed. It covers a valid sign-in, wrong domains and
look-alike domains, tampered, missing, expired and replayed state and cookies, tampered nonce,
expired, forged, unsigned and mismatched tokens, unverified emails, the email allow-list, Google
failures, sessions (expiry, tampering, key rotation, CORS), startup validation, and logging
that never contains secrets.

`npm run nx -- run auth-api:docker` publishes the Native AOT executable with no trimming
or AOT warnings and builds the image. The host avoids ASP.NET's OpenID Connect and cookie
authentication handlers, which are not AOT-compatible or need a persisted key ring.

## Failures and rollback

On `503` the user can simply try again. Persistent provider failures show up as
`ProviderUnavailable` events with a `FailureCategory`. A bad secret or setting stops the
revision from starting; fix the secret or Terraform value and deploy a new revision.

To switch sign-in off, clear `AUTH_API_BASE_URL` and run the websites-only workflow;
the button is disabled again. To undo an API deployment, move traffic to an earlier
revision as described in the root README's Cloud Run section.

References: [Google OpenID Connect](https://developers.google.com/identity/openid-connect/openid-connect),
[OAuth for server-side web apps](https://developers.google.com/identity/protocols/oauth2/web-server)
and [PKCE (RFC 7636)](https://datatracker.ietf.org/doc/html/rfc7636).
