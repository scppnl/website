using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The reads of the collection of access requests: the list and one request. Managers only, with the warnings about reservations.</summary>
internal sealed class AccessRequestReadEndpoint(IAccessRequestStore store, AccessRequestDtoFactory dtos, ILogger<AccessRequestReadEndpoint> logger)
{
    /// <summary>
    /// <c>GET /access/requests?status=</c>: 200 with the requests, the ones that start first first, optionally only those of
    /// one status; 400 for any other status; or 503 when they could not be read.
    /// </summary>
    internal async Task<Results<ApiResult<AccessRequestDto[]>, ApiErrorResult>> ListAsync(
        string? status, CancellationToken cancellationToken)
    {
        AccessRequestStatus? wanted = null;
        if (status is not null) {
            if (!EnumWireName.TryParse(status, AccessJsonContext.Default.AccessRequestStatus, out var parsed)) {
                return ApiResults.Validation(new Dictionary<string, string[]> { ["status"] = ["Use pending, approved or rejected."] });
            }

            wanted = parsed;
        }

        try {
            var requests = await store.ListAsync(wanted, cancellationToken);
            var ordered = requests
                .OrderBy(stored => stored.Request.Start)
                .ThenBy(stored => stored.Request.SubmittedAt)
                .ThenBy(stored => stored.Request.Id, StringComparer.Ordinal)
                .ToList();
            logger.LogInformation("Listed {RequestCount} access requests", ordered.Count);
            return ApiResults.Ok(await dtos.CreateAllAsync(ordered, cancellationToken), AccessJsonContext.Default.ApiResponseAccessRequestDtoArray);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access requests could not be read: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable("The requests could not be read");
        }
    }

    /// <summary><c>GET /access/requests/{id}</c>: 200 with the request, 404, or 503 when it could not be read.</summary>
    internal async Task<Results<ApiResult<AccessRequestDto>, ApiErrorResult>> GetAsync(string id, CancellationToken cancellationToken)
    {
        try {
            return await store.GetAsync(id, cancellationToken) is { } stored
                ? ApiResults.Ok(await dtos.CreateAsync(stored, cancellationToken), AccessJsonContext.Default.ApiResponseAccessRequestDto)
                : ApiResults.NotFound();
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Access request {AccessRequestId} could not be read: {FailureCategory}", id, exception.Category);
            return ApiResults.Unavailable("The request could not be read");
        }
    }
}
