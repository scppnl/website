namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>How much of the budgets of the current request is left, counted from its start. Scoped: one per request.</summary>
internal sealed class WebKeyDeadlines(RequestStart start, WebKeyBudgets budgets, TimeProvider clock)
{
    /// <summary>The least time that must be left in the request to start mailing the renter.</summary>
    internal TimeSpan MailMinimum => budgets.MailMinimum;

    /// <summary>Time left until issuing and revoking must be done; zero when it has passed.</summary>
    internal TimeSpan UntilCutoff => Left(budgets.WebKeyCutoff);

    /// <summary>Time left in the whole request; zero when it has passed.</summary>
    internal TimeSpan UntilRequestEnd => Left(budgets.Request);

    private TimeSpan Left(TimeSpan budget)
    {
        var left = start.Value + budget - clock.GetUtcNow();
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}
