namespace Scpp.Foundation.Access.Api.Decisions;

/// <summary>How far a request's smart-lock access in Bold is in line with its stored decision.</summary>
internal enum LockAccessSyncOutcome
{
    /// <summary>Every lock is as the decision says (or nothing was ever set up and nothing has to be).</summary>
    InSync,

    /// <summary>At least one lock could not be brought in line, or the outcome could not be recorded. Trying again may help.</summary>
    Failed,

    /// <summary>Bold has no user with the requester's e-mail address.</summary>
    UserNotFound,

    /// <summary>Bold has more than one user with the requester's e-mail address.</summary>
    UserAmbiguous,

    /// <summary>Bold could not be asked who the requester is.</summary>
    BoldUnavailable,

    /// <summary>The request no longer exists.</summary>
    NotFound,
}
