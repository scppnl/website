using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.JsonWebTokens;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>
/// Submitting an access request, which is open to every signed-in user. Reading them is for managers: <see cref="AccessRequestReadEndpoint"/>.
/// </summary>
internal sealed class AccessRequestsEndpoint(
    AccessRequestValidator validator, IAccessRequestStore store, IAccessRequestEmailSender email, BoldRequesterCheck boldCheck, BlockedPeriodReader blockedPeriods, AccessRequestSubmitter submitter, TimeProvider clock,
    ILogger<AccessRequestsEndpoint> logger)
{
    /// <summary>
    /// <c>POST /access/requests</c>: 201 with <c>Location</c> and the request, 400 for invalid input, 403 when the session has no
    /// e-mail address, 409 <c>period-reserved</c> when the period overlaps a time in which the clubhouse is rented (nothing is
    /// stored and the board is not mailed; Bold is not asked either, unless the reservation was approved after it was; 503 when
    /// that could not be checked, because a request is only stored when it is known to be free), 409 <c>bold-user-not-found</c> when Bold has no user with the requester's e-mail address (nothing is stored
    /// and the board is not mailed), or 503 when the request could not be stored. The requester is the signed-in user, never the
    /// body, and is the only address ever looked up in Bold (read-only). Bold being unreachable does not stop the request: the
    /// check at approval still applies. Once it is stored the board can be mailed once per requester per UTC hour. E-mail does not
    /// change the answer.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> PostAsync(
        SubmitAccessRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user.ToPerson() is not { } requester || user.FindFirstValue(JwtRegisteredClaimNames.Sub) is not { Length: > 0 } memberId) {
            return ApiResults.Forbidden("The session does not identify a requester");
        }

        if (await RefuseAsync(request, requester, cancellationToken) is { } refusal) {
            return refusal;
        }

        StoredAccessRequest? created;
        try {
            // The reservations were checked before Bold was asked; a booking approved since is found when the request is created.
            created = await submitter.CreateIfFreeAsync(NewRequest(request, requester), cancellationToken);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request could not be stored: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable("The request could not be saved");
        }

        if (created is null) {
            logger.LogInformation("Access request refused: the period is reserved");
            return ReservationProblems.PeriodReserved();
        }

        logger.LogInformation("Access request {AccessRequestId} submitted for {LockCount} locks", created.Request.Id, created.Request.Locks.Count);
        await NotifyBoardAsync(created.Request, memberId);
        return ApiResults.Created($"/access/requests/{created.Request.Id}", created.ToDto(), AccessJsonContext.Default.ApiResponseAccessRequestDto);
    }

    /// <summary>
    /// Null when the request may be stored; otherwise the answer that refuses it, from the cheapest check to the one that asks
    /// another service: the input, the reservations, and Bold's users.
    /// </summary>
    private async Task<ApiErrorResult?> RefuseAsync(SubmitAccessRequestDto request, AccessRequestPerson requester, CancellationToken cancellationToken)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        if (await CheckReservationsAsync(request, cancellationToken) is { } refusal) {
            return refusal;
        }

        return await boldCheck.HasNoUserAsync(requester.Email, cancellationToken) ? BoldProblems.UserNotFound() : null;
    }

    /// <summary>Null when the period is free; otherwise the answer that refuses the request. A check that cannot be done refuses too.</summary>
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

    private async Task NotifyBoardAsync(AccessRequestRecord request, string memberId)
    {
        try {
            // The request is stored. Complete the notification if the requester closes the page.
            if (await store.TryClaimBoardNotificationAsync(memberId, request.SubmittedAt, CancellationToken.None)) {
                await email.SendSubmittedAsync(request, CancellationToken.None);
            }
        } catch (GoogleUnavailableException exception) {
            logger.LogWarning(exception, "Access request {AccessRequestId}: board e-mail claim could not be confirmed ({FailureCategory})", request.Id, exception.Category);
        }
    }
}
