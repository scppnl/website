namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class WebKeyDeadlines(RequestStart start, WebKeyBudgets budgets, TimeProvider clock)
{
    internal TimeSpan MailMinimum => budgets.MailMinimum;

    internal TimeSpan UntilCutoff => Left(budgets.WebKeyCutoff);

    internal TimeSpan UntilRequestEnd => Left(budgets.Request);

    private TimeSpan Left(TimeSpan budget)
    {
        var left = start.Value + budget - clock.GetUtcNow();
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}
