namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class WebKeyDeadlines(RequestStart start, WebKeyBudgets budgets, TimeProvider clock)
{
    /// <summary>A write that is bounded by an expired budget would never get a chance, and a short one is still worth trying.</summary>
    private static readonly TimeSpan Floor = TimeSpan.FromSeconds(1);

    internal TimeSpan MailMinimum => budgets.MailMinimum;

    internal TimeSpan UntilCutoff => Left(budgets.WebKeyCutoff);

    internal TimeSpan UntilMailEnd => Left(budgets.Request - budgets.FinalizationReserve);

    internal TimeSpan ForFinalization => Left(budgets.Request) is var left && left > Floor ? left : Floor;

    private TimeSpan Left(TimeSpan budget)
    {
        var left = start.Value + budget - clock.GetUtcNow();
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}
