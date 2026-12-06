using System.Diagnostics;

namespace Scpp.Shared.Api.Hosting.Tracing;

/// <summary>The trace id of the current request.</summary>
public static class ApiTraceId
{
    private const string ItemKey = "Scpp.Shared.Api.Hosting.TraceId";

    /// <summary>
    /// The W3C trace id of the request's activity, which is the id in Cloud Trace and in the log events. When nothing listens for
    /// activities there is none, and the request gets one random W3C-shaped id that stays the same for the whole request.
    /// </summary>
    public static string Current(HttpContext context)
    {
        if (Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity) {
            return activity.TraceId.ToHexString();
        }

        if (context.Items.TryGetValue(ItemKey, out var existing) && existing is string id) {
            return id;
        }

        var created = ActivityTraceId.CreateRandom().ToHexString();
        context.Items[ItemKey] = created;
        return created;
    }
}
