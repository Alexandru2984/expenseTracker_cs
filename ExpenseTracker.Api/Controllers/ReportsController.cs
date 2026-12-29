using System.Globalization;
using System.Security.Claims;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Controllers;

/// <summary>Read-only views over the ledger, subscriptions and goals of the signed-in account.</summary>
[ApiController, Authorize, Route("api/reports")]
public sealed class ReportsController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    private static bool TryMonth(string? value, DateOnly today, out DateOnly month)
    {
        month = new DateOnly(today.Year, today.Month, 1);
        return value is null || DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month)
            && month.Year is >= 2000 and <= 2100;
    }
    private BadRequestObjectResult InvalidMonth() => BadRequest(new ProblemDetails { Title = "Luna trebuie să fie în formatul YYYY-MM, între 2000 și 2100." });

    [HttpGet("month")]
    public async Task<IActionResult> Month([FromQuery] string? month, CancellationToken ct) =>
        TryMonth(month, Today, out var at) ? Ok(await LedgerReport.BuildAsync(db, UserId, at, Today, ct)) : InvalidMonth();

    /// <summary>What falls on each day of a month: recorded money, expected payments, ending trials and goal deadlines.</summary>
    [HttpGet("calendar")]
    public async Task<IActionResult> Calendar([FromQuery] string? month, CancellationToken ct)
    {
        const int limit = 2000;
        var today = Today;
        if (!TryMonth(month, today, out var first)) return InvalidMonth();
        var next = first.AddMonths(1);
        var userId = UserId;
        var entries = await db.Ledger.AsNoTracking().Where(e => e.UserId == userId && e.OccurredOn >= first && e.OccurredOn < next)
            .OrderBy(e => e.OccurredOn).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id).Take(limit)
            .Select(e => new CalendarEvent(e.OccurredOn, e.Kind == LedgerKind.Income ? "income" : "expense", e.Title, e.Amount, e.Currency, e.Id)).ToListAsync(ct);
        var subscriptions = await db.Subscriptions.AsNoTracking().Where(s => s.UserId == userId && s.IsActive)
            .OrderBy(s => s.Id).Take(SubscriptionCapacity.Maximum).ToListAsync(ct);
        // An unpaid due date in the past stays on its day; future ones are projected from it.
        var due = subscriptions.SelectMany(s => SubscriptionInsights.Occurrences(s, first, next)
            .Where(date => date >= today || date == s.NextBillingDate)
            .Select(date => new CalendarEvent(date, date < today ? "overdue" : "due", s.Name, s.Cost, s.Currency, s.Id)));
        var trials = subscriptions.Where(s => s.TrialEndsOn >= first && s.TrialEndsOn < next)
            .Select(s => new CalendarEvent(s.TrialEndsOn!.Value, "trial", s.Name, null, null, s.Id));
        var goals = await db.SavingsGoals.AsNoTracking().Where(g => g.UserId == userId && !g.IsArchived && g.TargetDate >= first && g.TargetDate < next)
            .Select(g => new CalendarEvent(g.TargetDate!.Value, "goal", g.Name, g.TargetAmount, g.Currency, g.Id)).ToListAsync(ct);
        var events = due.Concat(trials).Concat(goals).Concat(entries).OrderBy(e => e.Date).ToList();
        return Ok(new { month = first.ToString("yyyy-MM"), asOfDate = today, truncated = events.Count > limit, events = events.Take(limit) });
    }

    private sealed record CalendarEvent(DateOnly Date, string Type, string Title, decimal? Amount, string? Currency, Guid Id);
}
