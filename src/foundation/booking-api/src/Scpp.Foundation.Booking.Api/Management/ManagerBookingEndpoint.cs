using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>A reservation a manager adds by hand: a phone call or an e-mail that did not come through the form.</summary>
internal sealed class ManagerBookingEndpoint(BookingChanger changer, BookingRequestValidator validator, TimeProvider clock,
    ILogger<ManagerBookingEndpoint> logger)
{
    /// <summary>
    /// <c>POST /bookings</c> with a manager's token: the same details as the form, without a security token or submission id, and
    /// optionally a <c>status</c> of <c>requested</c> (the default) or <c>approved</c>. The reservation gets a new id, <c>manager</c> as
    /// its source, and no mail goes to the rental team or the renter. Approved takes the dayparts: 409 <c>slot-taken</c> when another
    /// reservation holds one. 201 with the reservation; 400 or 503.
    /// </summary>
    internal async Task<Results<ApiResult<BookingDto>, ApiErrorResult>> AddAsync(BookingRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var errors = validator.ValidateAdded(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var booking = BookingRecords.Added(request, Guid.NewGuid().ToString("D"), request.Status ?? BookingStatus.Requested, user.EmailAddress() ?? "", clock.GetUtcNow());
        try {
            var result = await changer.ChangeAsync(null, booking, cancellationToken);
            if (ManagementResults.Problem(result) is { } failed) {
                return failed;
            }

            logger.LogInformation("Booking {BookingId} was added as {Status}", booking.Id, booking.Status);
            return ApiResults.Created($"/bookings/{booking.Id}", BookingMapper.ToDto(result.Stored!), BookingJsonContext.Default.ApiResponseBookingDto);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "A booking could not be added: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable(ManagementResults.StoreFailedMessage);
        }
    }
}
