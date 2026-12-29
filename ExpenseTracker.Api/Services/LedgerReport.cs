using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

public sealed record ReportCategory(string Category, decimal Amount, decimal PreviousAmount, int Count);
public sealed record ReportDay(DateOnly Date, decimal Expense, decimal Income);
public sealed record ReportMerchant(string Title, decimal Amount, int Count);
public sealed record ReportMonth(string Month, decimal Expense, decimal Income);
public sealed record ReportCurrency(string Currency, decimal Expense, decimal Income, int ExpenseCount,
    decimal PreviousExpense, decimal PreviousIncome, IReadOnlyList<ReportCategory> ByCategory,
    IReadOnlyList<ReportDay> ByDay, IReadOnlyList<ReportMerchant> Top, IReadOnlyList<ReportMonth> Trend);
public sealed record MonthReport(string Month, DateOnly AsOfDate, bool IsPartial, IReadOnlyList<ReportCurrency> Currencies);

/// <summary>
/// One month of the ledger, per currency; amounts in different currencies are never added together.
/// While the month is still running it is compared with the same days of the previous month.
/// </summary>
public static class LedgerReport
{
    private const int TrendMonths = 12;

    private sealed record Row(LedgerKind Kind, string Title, decimal Amount, string Currency, string Category, string CategoryKey, DateOnly OccurredOn);

    public static async Task<MonthReport> BuildAsync(AppDbContext db, Guid userId, DateOnly month, DateOnly today, CancellationToken ct)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var previous = first.AddMonths(-1);
        var partial = today >= first && today < last;
        var comparedUntil = partial ? previous.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(previous.Year, previous.Month)) - 1) : first.AddDays(-1);
        var rows = await db.Ledger.AsNoTracking()
            .Where(e => e.UserId == userId && e.OccurredOn >= previous && e.OccurredOn <= last)
            .OrderBy(e => e.OccurredOn).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .Select(e => new Row(e.Kind, e.Title, e.Amount, e.Currency, e.Category, e.CategoryKey, e.OccurredOn)).ToListAsync(ct);
        var trendStart = first.AddMonths(1 - TrendMonths);
        var trend = await db.Ledger.AsNoTracking()
            .Where(e => e.UserId == userId && e.OccurredOn >= trendStart && e.OccurredOn <= last)
            .GroupBy(e => new { e.OccurredOn.Year, e.OccurredOn.Month, e.Currency, e.Kind })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Currency, g.Key.Kind, Amount = g.Sum(e => e.Amount) }).ToListAsync(ct);

        var currencies = trend.GroupBy(t => t.Currency).Select(group =>
        {
            var own = rows.Where(r => r.Currency == group.Key).ToList();
            var current = own.Where(r => r.OccurredOn >= first).ToList();
            var before = own.Where(r => r.OccurredOn < first && r.OccurredOn <= comparedUntil).ToList();
            var expenses = current.Where(r => r.Kind == LedgerKind.Expense).ToList();
            var earlier = before.Where(r => r.Kind == LedgerKind.Expense).ToLookup(r => r.CategoryKey);
            decimal Sum(IEnumerable<Row> list, LedgerKind kind) => list.Where(r => r.Kind == kind).Sum(r => r.Amount);
            var byCategory = expenses.GroupBy(r => r.CategoryKey)
                .Select(g => new ReportCategory(Label(g.Last().Category), g.Sum(r => r.Amount), earlier[g.Key].Sum(r => r.Amount), g.Count()))
                // A category that dropped to nothing is news too.
                .Concat(earlier.Where(g => expenses.All(r => r.CategoryKey != g.Key))
                    .Select(g => new ReportCategory(Label(g.Last().Category), 0, g.Sum(r => r.Amount), 0)))
                .OrderByDescending(c => c.Amount).ThenByDescending(c => c.PreviousAmount).ThenBy(c => c.Category, StringComparer.Ordinal).ToList();
            return new ReportCurrency(group.Key, Sum(current, LedgerKind.Expense), Sum(current, LedgerKind.Income), expenses.Count,
                Sum(before, LedgerKind.Expense), Sum(before, LedgerKind.Income), byCategory,
                current.GroupBy(r => r.OccurredOn).Select(g => new ReportDay(g.Key, Sum(g, LedgerKind.Expense), Sum(g, LedgerKind.Income))).ToList(),
                expenses.GroupBy(r => r.Title.ToUpperInvariant()).Select(g => new ReportMerchant(g.Last().Title, g.Sum(r => r.Amount), g.Count()))
                    .OrderByDescending(m => m.Amount).ThenBy(m => m.Title, StringComparer.Ordinal).Take(5).ToList(),
                Enumerable.Range(0, TrendMonths).Select(offset =>
                {
                    var at = trendStart.AddMonths(offset);
                    decimal Total(LedgerKind kind) => group.Where(t => t.Year == at.Year && t.Month == at.Month && t.Kind == kind).Sum(t => t.Amount);
                    return new ReportMonth(at.ToString("yyyy-MM"), Total(LedgerKind.Expense), Total(LedgerKind.Income));
                }).ToList());
        }).OrderByDescending(c => c.ExpenseCount).ThenBy(c => c.Currency, StringComparer.Ordinal).ToList();
        return new(first.ToString("yyyy-MM"), today, partial, currencies);
    }

    private static string Label(string category) => string.IsNullOrWhiteSpace(category) ? CategoryKey.Uncategorized : category;
}
