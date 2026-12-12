using Microsoft.AspNetCore.Authorization;
using Microsoft.Net.Http.Headers;
using Scpp.Foundation.Booking.Api.Authentication;
using Scpp.Foundation.Booking.Api.Management;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Booking.Api.Endpoints;

/// <summary>
/// <c>POST /bookings</c> is open to the public, and is also how a manager adds a reservation by hand. Which of the two it is depends
/// on whether the request brings a token: with an <c>Authorization</c> header it is a manager's (401 when the token is not valid, 403
/// when it lacks the permission, never silently the public form); without one, the public rules apply.
/// </summary>
internal sealed class BookingPostEndpoint(BookingEndpoint form, ManagerBookingEndpoint manager, IAuthorizationService authorization)
{
    internal async Task<IResult> PostAsync(BookingRequestDto request, HttpContext context, CancellationToken cancellationToken)
    {
        if (!context.Request.Headers.ContainsKey(HeaderNames.Authorization)) {
            return await form.PostAsync(request, cancellationToken);
        }

        if (context.User.Identity?.IsAuthenticated != true) {
            return ApiResults.Unauthorized();
        }

        var result = await authorization.AuthorizeAsync(context.User, BookingPolicies.Manage);
        return result.Succeeded
            ? await manager.AddAsync(request, context.User, cancellationToken)
            : ApiResults.Forbidden("You are not allowed to manage reservations.");
    }
}
