namespace Scpp.Foundation.Access.Api.Endpoints;

internal enum AccessRequestDecisionResultKind
{
    Applied,

    NotFound,

    OwnRequest,

    Stale,

    BoldUserNotFound,

    BoldUserAmbiguous,

    BoldUnavailable,

    BoldUserChanged,

    PeriodNotSupported,

    Unavailable,
}
