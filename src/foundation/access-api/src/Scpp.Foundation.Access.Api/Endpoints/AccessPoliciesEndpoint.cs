using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.GoogleGroups;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The access policy per category. A change names, in <c>If-Match</c>, the version the manager saw.</summary>
internal sealed class AccessPoliciesEndpoint(
    AccessPolicyStore store, PolicyGroupCheck groups, TimeProvider clock, ILogger<AccessPoliciesEndpoint> logger)
{
    internal async Task<Results<ApiResult<AccessPolicyDto[]>, ApiErrorResult>> GetAsync(CancellationToken cancellationToken)
    {
        try {
            var policies = await store.ListAsync(cancellationToken);
            return ApiResults.Ok(policies.Select(policy => policy.ToDto()).ToArray(), AccessJsonContext.Default.ApiResponseAccessPolicyDtoArray);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access policies could not be read: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable("The access policies could not be read");
        }
    }

    internal async Task<Results<ApiResult<AccessPolicyDto>, ApiErrorResult>> PutAsync(
        string category, AccessPolicyRulesDto rules, string? ifMatch, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (CategoryOf(category) is not { } known) {
            return ApiResults.NotFound();
        }

        if (ConditionalRequests.RevisionOf(ifMatch) is not { } revision) {
            return ConditionalRequests.PolicyPreconditionRequired();
        }

        var wanted = AccessPolicyValidator.Normalize(rules);
        var errors = AccessPolicyValidator.Validate(known, wanted);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        if (user.ToPerson() is not { } manager) {
            return ApiResults.Forbidden("The session does not identify a manager");
        }

        var policy = new StoredAccessPolicy
        {
            Category = known,
            Rules = wanted,
            Revision = revision,
            UpdatedAt = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds()),
            UpdatedBy = manager,
        };
        try {
            return await SaveAsync(policy, cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access policy {Category} could not be saved: {FailureCategory}", policy.Category, exception.Category);
            return ApiResults.Unavailable("The access policy could not be saved");
        }
    }

    private async Task<Results<ApiResult<AccessPolicyDto>, ApiErrorResult>> SaveAsync(StoredAccessPolicy policy, CancellationToken cancellationToken)
    {
        // Checked before Google is asked, and again by Firestore's precondition when it writes.
        if (await store.GetRevisionAsync(policy.Category, cancellationToken) != policy.Revision) {
            return ConditionalRequests.PolicyStale();
        }

        if (await RefuseGroupsAsync(policy.Rules, cancellationToken) is { } refusal) {
            return refusal;
        }

        if (await store.SaveAsync(policy, cancellationToken) is not { } saved) {
            return ConditionalRequests.PolicyStale();
        }

        logger.LogInformation("Access policy {Category} saved with mode {PolicyMode}", policy.Category, policy.Rules.Mode);
        return ApiResults.Ok((policy with { Revision = saved }).ToDto(), AccessJsonContext.Default.ApiResponseAccessPolicyDto);
    }

    /// <summary>Only a rule that approves by itself is checked, so a category can be blocked or left to the board while Google is down.</summary>
    private async Task<ApiErrorResult?> RefuseGroupsAsync(AccessPolicyRules rules, CancellationToken cancellationToken)
    {
        if (rules.Mode != AccessPolicyMode.Auto || rules.Groups.Count == 0) {
            return null;
        }

        try {
            var unusable = await groups.FindUnusableAsync(rules.Groups, cancellationToken);
            return unusable.Count > 0 ? ApiResults.Validation(unusable) : null;
        } catch (GoogleGroupsException exception) {
            logger.LogError(exception,
                "Groups of an access policy could not be checked: {FailureCategory} in {GoogleOperation} with status {GoogleStatus} {GoogleErrorStatus}",
                exception.Category, exception.Operation, exception.StatusCode, exception.ErrorStatus);
            return ApiResults.Unavailable("The groups could not be checked");
        }
    }

    private static AccessRequestCategory? CategoryOf(string name) =>
        Enum.GetValues<AccessRequestCategory>().Cast<AccessRequestCategory?>()
            .FirstOrDefault(category => EnumWireName.Of(category!.Value, AccessJsonContext.Default.AccessRequestCategory) == name);
}
