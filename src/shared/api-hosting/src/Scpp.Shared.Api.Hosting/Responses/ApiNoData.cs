namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>Empty successes and all errors share <c>ApiResponse&lt;ApiNoData&gt;</c>, so one serialization contract covers them.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S2094:Classes should not be empty",
    Justification = "A marker type: it only names 'no data' as the type argument of ApiResponse<T>.")]
public sealed record ApiNoData;
