using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Logging;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Booking.Api.Endpoints;

internal sealed class BookingEndpoint(BookingRequestValidator validator, ILogger<BookingEndpoint> logger,
    TurnstileVerifier verifier, IBookingEmailSender emailSender)
{
    private const string VerificationFailedMessage = "Booking verification failed. Please try again.";

    internal async Task<Results<ApiEmptyResult, ApiErrorResult>> PostAsync(
        BookingRequestDto request, CancellationToken cancellationToken)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0) {
            return ApiResults.Validation(errors);
        }

        var verification = await verifier.VerifyAsync(request.TurnstileToken!, cancellationToken);
        if (verification != VerificationOutcome.Accepted) {
            return verification == VerificationOutcome.Rejected
                ? ApiResults.VerificationFailed(VerificationFailedMessage)
                : ApiResults.Unavailable(VerificationFailedMessage);
        }

        if (!await emailSender.SendAsync(request, cancellationToken)) {
            return ApiResults.Unavailable("Booking email could not be sent. Please try again.");
        }

        logger.LogInformation("Booking request received: {BookingRequest}",
            JsonSerializer.Serialize(BookingReceipt.From(request), BookingJsonContext.Default.BookingReceipt));
        return ApiResults.Empty();
    }
}
