# Foundation access API

The .NET 10 Native AOT API behind the foundation website's access requests
(toegangsverzoeken): members ask for access to the clubhouse locks, and managers decide on
those requests. This version sets up the API, its authentication and authorization and its
deployment. The routes answer `501` until the request handling is written.

## Endpoints

All paths are lowercase with no `/api` segment. The gateway forwards `/access-requests` to
this API (`https://api.blokhutdewildert.nl/access-requests`).

| Method and path | Who | Final behaviour | Now |
| --- | --- | --- | --- |
| `GET /` | anyone | plain text `Access API` (deployment smoke check) | 200 |
| `POST /access-requests` | any signed-in user | creates a request (`SubmitAccessRequestDto`: `locks`, `start`, `end`, `reason`): `201` with `Location` and an `AccessRequestDto`; `400` for an invalid body | 501 |
| `GET /access-requests?status=` | managers | the requests, optionally filtered by `pending`, `approved` or `rejected`; `400` for another status | 501 |
| `GET /access-requests/{id}` | managers | one request; `404` when unknown | 501 |
| `PUT /access-requests/{id}/decision` | managers | sets or replaces the decision (`AccessRequestDecisionDto`: `outcome`, `comment`, `notify`); idempotent; `200` with the updated request, `400` or `404` | 501 |
| `DELETE /access-requests/{id}/decision` | managers | withdraws the decision, so the request is pending again; `204`, or `404` | 501 |

A missing, invalid or expired token is `401` with `WWW-Authenticate: Bearer`; a valid token
without the manager permission is `403`. Unsupported methods on a route are `405`. An
anonymous request to an unknown path is also `401`, because the fallback policy requires a
signed-in user. The stubs answer `application/problem+json`. The contracts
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
`http://localhost:5083` as audience and allows `http://localhost:4200`.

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

Validation, Firestore storage with an `expiresAt` for retention, decisions and email are not
implemented. When they are, the stub endpoint classes become scoped classes with injected
dependencies. The frontend still needs a token service, an `Authorization` interceptor and
HTTP services in place of the simulated ones.
