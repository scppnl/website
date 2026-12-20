namespace Scpp.Foundation.Access.Api.Storage;

internal static class AccessRequestRetention
{
    internal const int Months = 3;

    internal static DateTimeOffset ExpiresAt(DateTimeOffset end) => end.AddMonths(Months);
}
