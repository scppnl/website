# Foundation access API

The .NET 10 Native AOT API behind the foundation website's access requests
(toegangsverzoeken): members ask for access to the clubhouse locks, and managers decide on
those requests. Submitting a request is written and stored in Firestore; reading and deciding
on requests answer `501` until their handling is written.

## Endpoints

All paths are lowercase with no `/api` segment. The gateway forwards `/access-requests` to
this API (`https://api.blokhutdewildert.nl/access-requests`).

| Method and path | Who | Final behaviour | Now |
| --- | --- | --- | --- |
| `GET /` | anyone | plain text `Access API` (deployment smoke check) | 200 |
| `POST /access-requests` | any signed-in user | creates a request (`SubmitAccessRequestDto`: `locks`, `start`, `end`, `reason`): `201` with `Location` and an `AccessRequestDto`; `400` for an invalid body; `503` when it could not be stored | 201 |
| `GET /access-requests?status=` | managers | the requests, optionally filtered by `pending`, `approved` or `rejected`; `400` for another status | 501 |
| `GET /access-requests/{id}` | managers | one request; `404` when unknown | 501 |
| `PUT /access-requests/{id}/decision` | managers | sets or replaces the decision (`AccessRequestDecisionDto`: `outcome`, `comment`, `notify`); idempotent; `200` with the updated request, `400` or `404` | 501 |
| `DELETE /access-requests/{id}/decision` | managers | withdraws the decision, so the request is pending again; `204`, or `404` | 501 |

### Submitting a request

```json
{ "locks": ["voordeur-grote-gebouw", "magazijn-buitendeur"],
  "start": "2026-12-28T16:00:00Z", "end": "2026-12-28T22:00:00Z",
  "reason": "Winterkamp welpen: opbouw." }
```

`locks` are lock ids (see `AccessLockId`), `start` and `end` are timestamps **with an offset**
(a time without one is a `400`, because it would be read in the server's zone), and the reason
is 10 to 500 characters once trimmed. The requester is never part of the body: the API takes the
`email` (lowercased) and `name` claims of the bearer token, so a member cannot ask on behalf of
someone else, and a token without an `email` is `403`. Validation (all problems at once, keyed
`locks`, `start`, `end`, `reason`): at least one lock, each only once; `start` not more than five
minutes in the past (the form checks it when the button is pressed); `end` after `start` and at
most two years ahead.

The API sets `status` (`pending`), `submittedAt` and a `history` with one `submitted` entry, and
answers `201` with `Location: /access-requests/{id}`:

```json
{ "id": "BBVjr4TU7Jtyj5c47tWd",
  "requester": { "email": "mila@scpp.nl", "name": "Mila Koster" },
  "locks": ["voordeur-grote-gebouw", "magazijn-buitendeur"],
  "start": "2026-12-28T16:00:00Z", "end": "2026-12-28T22:00:00Z",
  "reason": "Winterkamp welpen: opbouw.", "status": "pending",
  "submittedAt": "2026-12-03T18:10:00Z",
  "history": [{ "event": "submitted", "at": "2026-12-03T18:10:00Z", "revised": false }] }
```

`name` is `null` when the session has none. `decision` (`outcome`, `by`, `at`, `comment`,
`notified`) is left out while the request is pending and holds the latest decision otherwise.

### Storage

Each request is a document in the `access-requests` collection of the project's one Firestore
database (the document id is the request id), written with the Firestore REST API and the Cloud
Run service account's token from the metadata server (scope `datastore`). The document has the
fields of the response, with timestamps as Firestore timestamps, and `expiresAt`: three months
after `end`. Firestore's TTL policy (`infra/production/firestore.tf`) deletes the document
shortly after that. A clash of random ids is retried with a fresh id (three attempts); any other
failure is a `503` and is logged by category only. Nothing personal (e-mail, name, reason, token)
is logged.

### Errors

A missing, invalid or expired token is `401` with `WWW-Authenticate: Bearer`; a valid token
without the manager permission is `403`. Unsupported methods on a route are `405`. An
anonymous request to an unknown path is also `401`, because the fallback policy requires a
signed-in user. The routes that are not written yet answer `501` with `application/problem+json`. The contracts
(`Scpp.Foundation.Access.Contracts`) use strict string enums (integers are rejected) and
follow the frontend's `lock-access-request.ts` and `access-request.ts`. A request's history
records `submitted`, `approved`, `rejected` and `withdrawn` events, so undoing a decision in
the frontend is a `PUT` of the previous decision or a `DELETE`.

## Authentication and authorization

The session cookie of the auth API is host-only, so this API never sees it. Callers send the
bearer token that `POST /auth/token` of the [auth API](../auth-api/README.md#tokens-for-other-apis)
hands out. The API validates it offline with the keys of `GET {Access:Auth:Issuer}/auth/jwks`
(cached, refreshed at most hourly and, at most once a minute, for an unknown `kid`):

- algorithm `ES256` only, `typ` `at+jwt`, issuer `Access:Auth:Issuer`, audience
  `Access:Auth:Audience`, signature and lifetime (one minute of clock skew);
- claims are not remapped, so the policy reads `permissions` as sent by the auth API.

The management routes require the permission `Access:ManagePermission` in the token. Which
Google Workspace groups hold it is configured in the auth API (`Auth:Permissions`, set in
Terraform), not here. Tokens, emails and request bodies are never logged.

## Configuration

| Setting | Source | Meaning |
| --- | --- | --- |
| `Access__Auth__Issuer` | Cloud Run env | origin of the auth API (`https://auth.blokhutdewildert.nl`); the JWKS is read from `/auth/jwks` there |
| `Access__Auth__Audience` | Cloud Run env | the gateway's origin (`https://api.blokhutdewildert.nl`); must equal the auth API's `Auth:Tokens:Audience` |
| `Access__ManagePermission` | Cloud Run env | permission that allows management; default `access-requests.manage` |
| `Access__Firestore__ProjectId` | Cloud Run env | the Google Cloud project of the Firestore database; the host does not start without it |
| `Access__Firestore__EmulatorHost` | Development only | `host:port` of a local Firestore emulator; refused in any other environment |
| `Cors__AllowedOrigins__0..n` | Cloud Run env | explicit origins, no `*` |

Origins must be `https`, without a path; loopback `http` is only allowed in Development. The
host does not start with missing or invalid settings. CORS allows `GET`, `POST`, `PUT` and
`DELETE` with the `Authorization` and `Content-Type` headers and no credentials.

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

Reading and deciding (`GET /access-requests`, `GET /access-requests/{id}` and the decision
routes), e-mailing the requester and a Firestore index for the status filter are not
implemented; those routes answer `501`. The foundation site's manager page still uses sample
data.
