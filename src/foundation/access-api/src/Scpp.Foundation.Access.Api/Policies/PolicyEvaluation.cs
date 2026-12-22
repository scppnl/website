namespace Scpp.Foundation.Access.Api.Policies;

internal sealed record PolicyEvaluation(PolicyOutcome Outcome, IReadOnlyList<string> Reasons);
