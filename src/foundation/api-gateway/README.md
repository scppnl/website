# API gateway

A small TypeScript Cloudflare Worker (`scpp-api-gateway`) that serves the contact, booking and
access APIs from one hostname, `https://api.blokhutdewildert.nl`. Cloud Run domain
mappings cannot route by path, so this Worker does it.

| Path | Forwarded to |
| --- | --- |
| `/contact`, `/contact/...` | `CONTACT_API_ORIGIN` (contact API) |
| `/bookings`, `/bookings/...` | `BOOKING_API_ORIGIN` (booking API) |
| `/access-requests`, `/access-requests/...` | `ACCESS_API_ORIGIN` (access API) |
| anything else | `404`, an `application/json` error envelope (`not-found`) |

The origins are plain `vars` in `wrangler.json`. A missing or non-HTTPS origin answers
`500` (`internal-error`), and an unreachable API answers `502` (`unavailable`).

The gateway's own errors use the same envelope as the APIs, `{"data": null, "error": {"status", "code", "message"}, "trace": {"traceId": "…"}}`,
and send the trace id as `X-Trace-Id`. The trace id is the one of a valid incoming `traceparent`, otherwise
a new random one. For a request from one of the sites in `ALLOWED_ORIGINS` (`wrangler.json`; keep it equal to the APIs' CORS origins in
`infra/production/apis.tf`) they also carry `Access-Control-Allow-Origin` and `Access-Control-Expose-Headers: X-Trace-Id`, so the browser
lets the site read them. Answers of the APIs pass through untouched, including their own envelope and `X-Trace-Id`.

## What the gateway does and does not do

- It forwards method, body, query string and headers, and returns the API's response
  unchanged. Upstream redirects are not followed.
- It **drops the `Cookie` header**. The session cookie belongs to the auth API only. APIs behind the
  gateway authenticate with a bearer token instead: the foundation site gets one from the auth API
  (`POST /auth/token`) and sends it in `Authorization`, which the gateway forwards untouched.
- **CORS, validation, Turnstile and token checks stay in the APIs.** Preflights (`OPTIONS`) pass straight
  through, so the allowed origins are still the ones in `infra/production/apis.tf`.
  Turnstile checks the *site's* hostname, not the API's, so it is unaffected.
- **The auth API is not behind it.** The auth API compares the request host with
  `Auth:ApiOrigin` and the flow cookie is host-only, so it is served from its own
  hostname, `auth.blokhutdewildert.nl` (see the [auth guide](../auth-api/README.md)).
- No API reads the client IP, so the proxy hop changes nothing for them.

## Development

Node 24 and the pinned npm are required (see the root README).

```sh
npm ci
npm test          # typecheck + unit tests (node:test, no network)
npm run build     # wrangler dry run: bundles and validates the config, no credentials
npm run dev       # wrangler dev on http://localhost:8787, forwarding to the real APIs
```

Try it locally with:

```sh
curl -i -X OPTIONS http://localhost:8787/contact \
  -H 'Origin: https://blokhutdewildert.nl' -H 'Access-Control-Request-Method: POST'
```

## Deployment

CI publishes the Worker on pushes to `main` that affect this project (a **sites_only**
dispatch does not). `eng/gateway.mjs` deploys with the pinned Wrangler and then checks the
live `workers.dev` URL: a CORS preflight for `/contact`, `/bookings` and `/access-requests` must return `204`
with the allowed origin, and an unknown path must return `404`.

### One-time setup (administrator)

1. Create the Worker once, because CI only updates existing Workers. From this directory,
   with an account-scoped token in `CLOUDFLARE_API_TOKEN` and
   `CLOUDFLARE_ACCOUNT_ID=92f5552d0543ddca6c17f012ab294a9f`: `npx wrangler deploy`.
2. Add `scpp-api-gateway` to the scope of the `CLOUDFLARE_API_TOKEN` environment secret
   (Editor on that Worker).
3. Once the `blokhutdewildert.nl` zone is active, add the custom domain in the dashboard:
   **Workers & Pages → scpp-api-gateway → Settings → Domains & Routes → Add → Custom
   Domain → `api.blokhutdewildert.nl`**. Cloudflare creates the DNS record and certificate.
   It is not in `wrangler.json` so the CI token needs no zone permissions.
4. Set the repository Actions variables `CONTACT_API_BASE_URL` and `BOOKING_API_BASE_URL`
   to `https://api.blokhutdewildert.nl` (no path), then run **CI → Run workflow → main**
   with **sites_only** enabled so both websites are rebuilt.

Rollback works as for the sites: roll back in Cloudflare's **Deployments** view, then fix
or revert on `main`.
