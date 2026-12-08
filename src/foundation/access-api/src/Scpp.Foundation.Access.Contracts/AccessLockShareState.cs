using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>Whether a lock's smart-lock access, the share in Bold, is in place for a request.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<AccessLockShareState>))]
public enum AccessLockShareState
{
    /// <summary>The member can open the lock for the requested period.</summary>
    [JsonStringEnumMemberName("granted")]
    Granted,

    /// <summary>No access to the lock is set up, because the request is not approved (any more) or its period has ended.</summary>
    [JsonStringEnumMemberName("removed")]
    Removed,

    /// <summary>Bold could not be brought in line with the request for this lock; trying again may help.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
