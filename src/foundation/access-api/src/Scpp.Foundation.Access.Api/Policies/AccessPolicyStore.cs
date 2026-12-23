using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Firestore;
using EnumWireName = Scpp.Foundation.Access.Api.Storage.EnumWireName;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>Every failure of Firestore, including a document of an unexpected shape, is a <see cref="GoogleUnavailableException"/>.</summary>
internal sealed class AccessPolicyStore(FirestoreClient firestore, FirestoreSettings settings)
{
    internal const string Collection = "access-policies";

    /// <summary>Every category in the order of the request form, with its defaults while it has no saved policy.</summary>
    internal async Task<IReadOnlyList<StoredAccessPolicy>> ListAsync(CancellationToken cancellationToken)
    {
        try {
            var documents = await firestore.QueryAsync(FirestoreQuery.All(Collection), cancellationToken);
            return [.. Enum.GetValues<AccessRequestCategory>().Select(category =>
                documents.FirstOrDefault(document => document.Id == IdOf(category)) is { } found
                    ? AccessPolicyDocument.Read(category, found)
                    : AccessPolicyDefaults.For(category))];
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    internal async Task<StoredAccessPolicy> GetAsync(AccessRequestCategory category, CancellationToken cancellationToken)
    {
        try {
            return await firestore.GetAsync(Collection, IdOf(category), cancellationToken) is { } document
                ? AccessPolicyDocument.Read(category, document)
                : AccessPolicyDefaults.For(category);
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    /// <summary>The revision now. The rules are not read, so a policy of an unexpected shape can still be replaced.</summary>
    internal async Task<string> GetRevisionAsync(AccessRequestCategory category, CancellationToken cancellationToken)
    {
        try {
            return (await firestore.GetAsync(Collection, IdOf(category), cancellationToken))?.UpdateTime ?? StoredAccessPolicy.Unsaved;
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    /// <summary>Read in a transaction, so the commit that ends it does not apply when the policy is saved in the meantime.</summary>
    internal async Task<string> ReadRevisionAsync(
        AccessRequestCategory category, FirestoreTransaction transaction, CancellationToken cancellationToken)
    {
        var id = IdOf(category);
        try {
            // A range of one id: every other id that starts with it sorts from "{id}-" on.
            var documents = await firestore.QueryAsync(FirestoreQuery.IdRange(settings, Collection, id, id + "-"), transaction, cancellationToken);
            return documents.FirstOrDefault(document => document.Id == id)?.UpdateTime ?? StoredAccessPolicy.Unsaved;
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    /// <summary>
    /// Writes only over the version the policy's revision names, or creates the policy when that is <c>unsaved</c>. Returns the new
    /// revision, or <see langword="null"/> when somebody else wrote it first.
    /// </summary>
    internal async Task<string?> SaveAsync(StoredAccessPolicy policy, CancellationToken cancellationToken)
    {
        var id = IdOf(policy.Category);
        var content = AccessPolicyDocument.ToContent(policy.Rules, policy.UpdatedBy!, policy.UpdatedAt!.Value);
        var revision = policy.Revision;
        try {
            var result = revision == StoredAccessPolicy.Unsaved
                ? await firestore.CreateAsync(Collection, id, content, cancellationToken)
                : await firestore.UpdateAsync(Collection, id, new FirestoreUpdate(revision, AccessPolicyDocument.Fields, content), cancellationToken);
            return result.Outcome == FirestoreWriteOutcome.Written ? result.UpdateTime : null;
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    internal static string IdOf(AccessRequestCategory category) => EnumWireName.Of(category, AccessJsonContext.Default.AccessRequestCategory);
}
