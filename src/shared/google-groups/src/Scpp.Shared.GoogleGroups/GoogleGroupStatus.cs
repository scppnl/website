namespace Scpp.Shared.GoogleGroups;

/// <summary>Whether a configured group can grant anything.</summary>
public enum GoogleGroupStatus
{
    Usable,

    NotFound,

    /// <summary>Anyone who may add members to an ordinary mailing list could otherwise give someone access.</summary>
    NoSecurityLabel,

    /// <summary>
    /// Google answered <c>403</c>. It does so both for a missing role and for a group outside the organization, and sometimes for
    /// an unknown one, so the three cannot be told apart.
    /// </summary>
    NotReadable,
}
