namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>What was found out about a requester before storing: whether Bold knows them, and whether the policy may approve.</summary>
internal sealed record SubmissionCheck
{
    public required bool HasNoBoldUser { get; init; }

    public AutomaticApproval? Approval { get; init; }
}
