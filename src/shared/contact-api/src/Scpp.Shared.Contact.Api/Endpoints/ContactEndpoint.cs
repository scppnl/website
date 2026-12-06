using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Api.Hosting.Tracing;
using Scpp.Shared.Contact.Api.Interfaces;
using Scpp.Shared.Contact.Api.Verification;
using Scpp.Shared.Contact.Models;

namespace Scpp.Shared.Contact.Api.Endpoints;

internal static class ContactEndpoint
{
    private const string VerificationFailedMessage = "Contact verification failed. Please try again.";

    internal static async Task<Results<ApiEmptyResult, ApiErrorResult>> PostAsync(
        ContactRequest request, HttpContext context, IContactSubmissionService service,
        CancellationToken cancellationToken)
    {
        var result = await service.SubmitAsync(request, ApiTraceId.Current(context), cancellationToken);
        if (result.Validation.Errors.Count > 0)
        {
            return ApiResults.Validation(result.Validation.Errors);
        }
        if (result.Verification != VerificationOutcome.Accepted)
        {
            return result.Verification == VerificationOutcome.Rejected
                ? ApiResults.VerificationFailed(VerificationFailedMessage)
                : ApiResults.Unavailable(VerificationFailedMessage);
        }

        if (result.Delivered != true)
        {
            return ApiResults.Unavailable("Contact email could not be sent. Please try again.");
        }

        return ApiResults.Empty();
    }
}
