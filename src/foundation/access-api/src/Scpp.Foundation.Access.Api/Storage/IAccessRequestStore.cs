namespace Scpp.Foundation.Access.Api.Storage;

internal interface IAccessRequestStore
{
    /// <summary>
    /// Stores a new request and returns it as stored, which can carry another id than the one given when that one was taken.
    /// Throws <see cref="Google.GoogleUnavailableException"/> when the request could not be stored.
    /// </summary>
    Task<AccessRequestRecord> CreateAsync(AccessRequestRecord request, CancellationToken cancellationToken);
}
