namespace Scpp.Shared.Api.Hosting.Tracing;

public static class ApiHeaders
{
    /// <summary>The response header that carries the trace id on every response, enveloped or not.</summary>
    public const string TraceId = "X-Trace-Id";
}
