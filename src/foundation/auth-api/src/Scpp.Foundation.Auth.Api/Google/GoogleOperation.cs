namespace Scpp.Foundation.Auth.Api.Google;

/// <summary>The Google call that failed, for the log.</summary>
internal enum GoogleOperation
{
    TokenExchange,
    OidcConfiguration,
    MetadataToken,
    GroupsLookup,
    GroupsGet,
    MembershipsList,
}
