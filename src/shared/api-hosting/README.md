# API hosting

The library every .NET API of this repository builds on. It holds what the APIs must do the same
way: one response envelope, the trace id on every response, tracing to Google Cloud Trace, and the
logging setup. It is AOT-compatible and has no endpoints of its own.

Changing it changes all four API images, so **bump the version of every API** (`access-api`,
`auth-api`, `booking-api`, `contact-api`) in the same change; CI's "Check API image versions are
unused" otherwise fails.

## The response envelope

Every JSON response of every endpoint has this body:

```json
{
  "data": { "id": "abc" },
  "error": null,
  "trace": { "traceId": "4bf92f3577b34da6a3ce929d0e0e4736" }
}
```

```json
{
  "data": null,
  "error": {
    "status": 400,
    "code": "validation-failed",
    "message": "One or more fields are not valid.",
    "fields": { "start": ["The start cannot be in the past."] }
  },
  "trace": { "traceId": "4bf92f3577b34da6a3ce929d0e0e4736" }
}
```

- `data` and `error` are always present; one of them is `null`. `fields` is there for
  `validation-failed`, keyed by camelCase field name, and for any other error that
  `ApiResults.Error(status, code, message, fields)` is given fields for (for example a `409` that
  names the dayparts that are taken).
- `trace.traceId` is the W3C trace id: 32 lowercase hexadecimal characters. It is the id of the
  span in Cloud Trace and of the `TraceId` of every log event of the request. With a `traceparent`
  header on the request it is that header's trace id.
- Success is `200` (`Ok`, `Empty`) or `201` with a `Location` header (`Created`). What used to answer
  `204 No Content` answers `200` with `"data": null`, because a 204 has no body to carry the trace.
- `message` is for a person and never holds personal data or exception details.

| `error.code` | Status | Meaning |
| --- | --- | --- |
| `validation-failed` | 400 | The input is not valid; see `fields` |
| `bad-request` | 400 | The request could not be read (malformed JSON) |
| `unauthorized` | 401 | Not signed in; `WWW-Authenticate` is kept |
| `forbidden` | 403 | Signed in, but not allowed |
| `verification-failed` | 403 | A verification (Turnstile) failed |
| `not-found` | 404 | No such route or resource |
| `method-not-allowed` | 405 | The route does not take this method; `Allow` is kept |
| `conflict` | 409 | Somebody else changed the resource |
| `unsupported-media-type` | 415 | The body is not `application/json` |
| `unavailable` | 503 | A dependency (Google, the mail service) could not be reached |
| `not-implemented` | 501 | The route exists but is not built yet |
| `internal-error` | 500 | An exception nobody handled |

Not in the envelope, because other software reads them: `GET /` (a plain-text identity that the
deployment's smoke check compares), the auth API's `GET /auth/jwks` (RFC 7517) and its OAuth
redirects. They still carry the `X-Trace-Id` header, as does every response.

### Using it in an endpoint

```csharp
internal Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> GetAsync(...) =>
    ... ApiResults.Ok(dto, AccessJsonContext.Default.ApiResponseAccessRequestDto)
    ... ApiResults.NotFound()
```

Pass the JSON type info of `ApiResponse<T>` from the API's own `JsonSerializerContext`; register the
type there with `[JsonSerializable(typeof(ApiResponse<AccessRequestDto>))]`. The type info is an
argument, not looked up, so a missing registration is a compile error and not a failure that only
shows up in the Native AOT build. Responses without data (`Empty`, every error) use the library's
own context.

### Host setup

```csharp
builder.AddApiLogging();
configure?.Invoke(builder);
builder.AddApiTelemetry("contact-api", typeof(ContactApi).Assembly);
var app = builder.Build();
app.UseApiRequestLogging();
app.UseApiHosting();   // after request logging, before CORS and authentication
app.UseCors();
```

Add `.WithExposedHeaders(ApiHeaders.TraceId)` to every CORS policy so browsers can read the header.

`UseApiHosting` turns an exception that nothing handled into `500 internal-error` (and logs it once,
with the method and path), and gives 404, 405, 415, unreadable requests and the authentication's 401
and 403 the envelope. Headers that were already set, such as CORS headers and `WWW-Authenticate`,
stay.

## Tracing

Tracing is always on: every request is a server span and every outgoing HTTP call a client span, so
the trace id exists with or without export. The sampler records everything, regardless of the
`sampled` flag of an incoming `traceparent`. Query string values are redacted in spans by the
instrumentation (`?code=Redacted`), which matters for the OAuth callback.

Export to Cloud Trace is off unless configured:

| Setting | Default | Meaning |
| --- | --- | --- |
| `Telemetry:Enabled` | `false` | Send spans to Cloud Trace |
| `Telemetry:ProjectId` | none | The Google Cloud project; required when enabled; the `gcp.project_id` resource attribute |
| `Telemetry:Endpoint` | `https://telemetry.googleapis.com/v1/traces` | OTLP/HTTP traces endpoint. `https` only, except `http` on this machine for a local collector. Only the default endpoint gets the service account's token; any other collector receives the spans without a Google credential |
| `Telemetry:SamplingRatio` | `1` | The share of traces to record, 0 to 1 |

On Cloud Run the exporter signs its requests to the default endpoint with the service account's access
token from the metadata server (`cloud-platform` scope), on both of the exporter's send paths. The
service account needs `roles/telemetry.tracesWriter`, `roles/serviceusage.serviceUsageConsumer` (for the
quota project) and the project needs the Telemetry API enabled (see `infra/`). Calls to the collector and to the metadata
server are not traced themselves. Spans are exported in batches every two seconds and flushed when
the host stops; Cloud Run throttles CPU between requests, so a span can arrive a little late.

To see traces locally, run a collector on `http://localhost:4318` and start an API with
`Telemetry__Enabled=true`, `Telemetry__ProjectId=demo-scpp` and
`Telemetry__Endpoint=http://localhost:4318/v1/traces`.

## Logging

`AddApiLogging` and `UseApiRequestLogging` configure Serilog behind `Microsoft.Extensions.Logging`
(Information by default, Warning for `Microsoft.AspNetCore` and `System`) with readable console
output that includes `{TraceId} {SpanId}`. Application code uses `ILogger<T>` and structured message
templates only.
