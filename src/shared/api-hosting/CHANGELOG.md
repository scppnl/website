# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.1] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.0] - 2026-12-13

First stable version. The version number is the only change: nothing in the code or the contract differs from 0.0.3.

## [0.0.3] - 2026-12-12

### Added

- `ApiResults.Error` has an overload with `fields`, so an error with its own code can say which fields it is about, as
  `validation-failed` does.

## [0.0.2] - 2026-12-06

### Fixed

- The spans still waiting when the host stops are always sent: the tracer provider is shut down, which
  waits for the batch exporter to empty its queue, instead of flushed, which could return before the
  export in progress had arrived.

## [0.0.1] - 2026-12-06

### Added

- The response envelope every API answers with: `{ "data", "error", "trace": { "traceId" } }`, with
  the results (`ApiResults.Ok`, `Created`, `Empty`, `Validation`, `Error` and the usual errors) that
  endpoints return.
- `UseApiHosting`: the `X-Trace-Id` header on every response, and the envelope for exceptions nobody
  handled and for the error statuses the framework answers without a body (404, 405, 415, a request
  that cannot be read, the 401 and 403 of the authentication).
- `AddApiTelemetry`: OpenTelemetry tracing for incoming and outgoing HTTP calls, exported to Google
  Cloud Trace over OTLP when `Telemetry:Enabled` is true, signed with the service account's token
  from the metadata server. Both of the exporter's send paths (synchronous and asynchronous) are
  signed, and only requests to the default Google endpoint carry the token: another collector, on
  this machine or on the internet, gets the spans without a Google credential.
- The Serilog setup of the APIs (`AddApiLogging`, `UseApiRequestLogging`), moved here from the four
  APIs, with the trace and span id in the console output.
- A client that leaves while the response is being written is not logged as a server error: the
  status `499` is set only while the headers have not been sent.
