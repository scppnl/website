# API authentication

The library the APIs use to accept the bearer tokens of the auth API. It validates a token offline
against the keys the auth API publishes, adds the rule that every caller names an e-mail address, and
adds policies for the permissions in the token. It is AOT-compatible and has no endpoints of its own.

The access API still has its own copy of this code (`AccessAuthentication`); it moves onto the library
in a later change. The booking API uses the library.

## Using it

```csharp
var builder = WebApplication.CreateSlimBuilder(args);
// ... configuration is complete here: the settings are read now, and the host does not start without them.
builder.AddBearerAuthentication("Booking:Auth");
builder.AddPermissionPolicy("manage-bookings", "Booking:ManagePermission");

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => "OK").AllowAnonymous();
app.MapGet("/bookings", () => "…").RequireAuthorization("manage-bookings");
```

- `AddBearerAuthentication(section)` reads `{section}:Issuer` and `{section}:Audience`, adds the scheme
  and sets the **fallback policy**: a signed-in user whose token has a non-empty `email`. A route is
  therefore closed unless it says `AllowAnonymous`. Signed-in without an e-mail address is `403`.
- `AddPermissionPolicy(policy, setting)` adds a policy for signed-in users whose token holds the
  permission that the configuration key `setting` names (an exact match on one of the `permissions`
  claims). An overload takes a default for a setting that is absent.
- `User.EmailAddress()` is the e-mail address from the token, in lowercase. Never take who made a
  change from a request body.

## Validation

As in the [access API's README](../../foundation/access-api/README.md#authentication-and-authorization):

- algorithm `ES256` only, `typ` `at+jwt`, the configured issuer and audience, signature and lifetime (one
  minute of clock skew);
- the token must name a key (`kid`) that the auth API publishes at `{Issuer}/auth/jwks`; it is never tried
  against every key, and `jwk` or `jku` headers are ignored. The keys are cached, refreshed at most hourly
  and, at most once a minute, for an unknown `kid`;
- only the shape the auth API issues: exactly one audience, `sub`, `jti` and `iat` present, `iat` not in the
  future, a lifetime of at most five minutes (the auth API's `TokenEndpoint.Lifetime`; change both
  together);
- only P-256 signing keys for ES256 with a `kid` are taken from the key set;
- claims are not remapped, so policies read `permissions` as the auth API sends it.

When the key set cannot be fetched nobody is signed in (`401`): the API fails closed. Only the reason
category of a refused token is logged, never the token, its claims or the address.

## Settings

| Setting | Meaning |
| --- | --- |
| `{section}:Issuer` | origin of the auth API (`https://auth.blokhutdewildert.nl`) |
| `{section}:Audience` | the gateway's origin (`https://api.blokhutdewildert.nl`); must equal the auth API's `Auth:Tokens:Audience` |

Both are bare HTTPS origins; loopback over HTTP is allowed in Development only. A permission setting is a
lowercase dotted name such as `bookings.manage`. Anything else stops the host from starting.

## Tests

`ApiAuthentication.JwksClient` names the HTTP client that fetches the key set, so a test host replaces the
auth API with a stub. `npm run nx -- test api-authentication` runs the unit tests.

## Changes

Changing this library changes the APIs that use it: bump the version of each of them in the same change.
See the [changelog](CHANGELOG.md).
