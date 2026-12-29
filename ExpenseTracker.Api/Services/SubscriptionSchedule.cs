using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Due dates of a subscription. BillingDay remembers the original day once the date has moved, so a
/// plan due on the 31st goes January 31, February 28, March 31 instead of staying on the 28th.
/// </summary>
public static class SubscriptionSchedule
{
    public static int StepMonths(BillingPeriod period) => period == BillingPeriod.Yearly ? 12 : 1;

    /// <summary>The due date after a number of periods. Throws ArgumentOutOfRangeException past year 9999.</summary>
    public static DateOnly After(SubscriptionItem item, int periods)
    {
        if (periods == 0) return item.NextBillingDate;
        var month = item.NextBillingDate.AddMonths(periods * StepMonths(item.BillingPeriod));
        var day = item.BillingDay > 0 ? item.BillingDay : item.NextBillingDate.Day;
        return new DateOnly(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    public static void Advance(SubscriptionItem item, int periods = 1)
    {
        var next = After(item, periods);
        if (item.BillingDay == 0) item.BillingDay = item.NextBillingDate.Day;
        item.NextBillingDate = next;
    }

    /// <summary>Moves to the first due date that is later than the current one and not before the given day.</summary>
    public static void SkipTo(SubscriptionItem item, DateOnly day)
    {
        do Advance(item); while (item.NextBillingDate < day);
    }
}
