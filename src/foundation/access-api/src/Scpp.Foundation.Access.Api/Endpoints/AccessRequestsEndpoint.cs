using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.JsonWebTokens;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

internal sealed class AccessRequestsEndpoint(
    AccessRequestValidator validator, AccessPolicyStore policies, AutomaticApprovalCheck automatic, BlockedPeriodReader blockedPeriods, AccessRequestSubmitter submitter, SubmissionFollowUp followUp,
    TimeProvider clock, ILogger<AccessRequestsEndpoint> logger)
{
    /// <summary>The requester is the signed-in user, never the body, and is the only address ever looked up in Bold (read-only). Bold being unreachable does not stop the request: the check at approval still applies.</summary>
    internal async Task<Results<ApiResult<SubmittedAccessRequestDto>, ApiErrorResult>> PostAsync(
        SubmitAccessRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } requester || user.FindFirstValue(JwtRegisteredClaimNames.Sub) is not { Length: > 0 } memberId) {
            return ApiResults.Forbidden("The session does not identify a requester");
        }

        var errors = validator.Validate(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var (problem, created) = await StoreAsync(request, requester, cancellationToken);
        if (created is null) {
            return problem!;
        }

        logger.LogInformation("Access request {AccessRequestId} submitted for {LockCount} locks", created.Request.Id, created.Request.Locks.Count);
        var latest = await followUp.CompleteAsync(created, memberId);
        return ApiResults.Created($"/access/requests/{created.Request.Id}", latest.ToSubmittedDto(), AccessJsonContext.Default.ApiResponseSubmittedAccessRequestDto);
    }

    /// <summary>The stored request, or why there is none.</summary>
    private async Task<(ApiErrorResult? Problem, StoredAccessRequest? Created)> StoreAsync(
        SubmitAccessRequestDto request, AccessRequestPerson requester, CancellationToken cancellationToken)
    {
        try {
            var policy = await policies.GetAsync(request.Category!.Value, cancellationToken);
            var (refusal, approval) = await RefuseAsync(request, policy, requester, cancellationToken);
            if (refusal is not null) {
                return (refusal, null);
            }

            // The reservations were checked before Bold was asked; a booking approved since is found when the request is created.
            if (await submitter.CreateIfFreeAsync(NewRequest(request, requester), approval, cancellationToken) is { } created) {
                return (null, created);
            }
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request could not be stored: {FailureCategory}", exception.Category);
            return (ApiResults.Unavailable("The request could not be saved"), null);
        }

        logger.LogInformation("Access request refused: the period is reserved");
        return (ReservationProblems.PeriodReserved(), null);
    }

    /// <summary>The cheapest check comes first and the ones that ask another service last: the policy, the reservations, then Bold's users and, for an automatic rule, the groups.</summary>
    private async Task<(ApiErrorResult? Refusal, AutomaticApproval? Approval)> RefuseAsync(
        SubmitAccessRequestDto request, StoredAccessPolicy policy, AccessRequestPerson requester, CancellationToken cancellationToken)
    {
        if (policy.Rules.Mode == AccessPolicyMode.Block) {
            logger.LogInformation("Access request refused: {Category} is blocked by the access policy", policy.Category);
            return (PolicyProblems.CategoryBlocked(), null);
        }

        if (await CheckReservationsAsync(request, cancellationToken) is { } reserved) {
            return (reserved, null);
        }

        var check = await automatic.CheckAsync(policy, new(request.Locks, request.Start, request.End), requester.Email, cancellationToken);
        return (check.HasNoBoldUser ? BoldProblems.UserNotFound() : null, check.Approval);
    }

    private async Task<ApiErrorResult?> CheckReservationsAsync(SubmitAccessRequestDto request, CancellationToken cancellationToken)
    {
        try {
            if ((await blockedPeriods.ReadAsync(request.Start.ToUniversalTime(), request.End.ToUniversalTime(), null, cancellationToken)).Count > 0) {
                logger.LogInformation("Access request refused: the period is reserved");
                return ReservationProblems.PeriodReserved();
            }

            return null;
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Reservations could not be checked: {FailureCategory}", exception.Category);
            return ReservationProblems.Unavailable();
        }
    }

    private AccessRequestRecord NewRequest(SubmitAccessRequestDto request, AccessRequestPerson requester)
    {
        // Seconds are plenty, and the stored and returned values then agree to the digit.
        var submittedAt = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var end = request.End.ToUniversalTime();
        return new AccessRequestRecord
        {
            Id = AccessRequestId.New(),
            Requester = requester,
            Locks = request.Locks,
            Start = request.Start.ToUniversalTime(),
            End = end,
            Reason = request.Reason.Trim(),
            Category = request.Category is { } category
                ? EnumWireName.Of(category, AccessJsonContext.Default.AccessRequestCategory)
                : throw new InvalidOperationException("The request must be validated before storage."),
            SubmittedAt = submittedAt,
            ExpiresAt = AccessRequestRetention.ExpiresAt(end),
            History = [new AccessRequestHistoryRecord { Event = AccessHistoryEvent.Submitted, At = submittedAt }],
        };
    }
}
