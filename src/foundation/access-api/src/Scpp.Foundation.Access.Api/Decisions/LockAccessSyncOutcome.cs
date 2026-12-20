namespace Scpp.Foundation.Access.Api.Decisions;

internal enum LockAccessSyncOutcome
{
    InSync,

    Failed,

    UserNotFound,

    UserAmbiguous,

    BoldUnavailable,

    NotFound,
}
