using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Infrastructure;
using ExpenseTracker.Api.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>What a phone or a calendar service reads through the private link of an account.</summary>
public sealed class CalendarFeeds(AppDbContext db, TimeProvider clock)
{
    public const int MaximumEvents = 2000;

    public static string NewKey() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("calendar-feed:v1:" + key)));

    /// <summary>The calendar behind a key, or null when no account has that key.</summary>
    public async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        var hash = Hash(key);
        var feed = await db.CalendarFeeds.SingleOrDefaultAsync(f => f.KeyHash == hash, ct);
        if (feed is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var subscriptions = await db.Subscriptions.AsNoTracking().Where(s => s.UserId == feed.UserId && s.IsActive)
            .OrderBy(s => s.NextBillingDate).ThenBy(s => s.Id).Take(SubscriptionCapacity.Maximum).ToListAsync(ct);
        var goals = await db.SavingsGoals.AsNoTracking().Where(g => g.UserId == feed.UserId && !g.IsArchived && g.TargetDate >= today)
            .OrderBy(g => g.TargetDate).ThenBy(g => g.Id).Take(MaximumEvents).Select(g => new { g.Id, g.Name, g.TargetDate }).ToListAsync(ct);
        var events = subscriptions.SelectMany(s => Events(s, today, feed.IncludeAmounts))
            .Concat(goals.Select(g => new CalendarEvent($"goal-{g.Id:D}", g.TargetDate!.Value, $"Termen: {g.Name}", "Termenul unui obiectiv de economisire.")))
            .OrderBy(e => e.Date).ThenBy(e => e.Uid, StringComparer.Ordinal).Take(MaximumEvents);
        var content = CalendarExport.Build(events, now, "Expense Tracker");
        // Good enough to see that the link is in use, without a write for every request.
        if (feed.LastReadAt is null || feed.LastReadAt < now.AddHours(-1))
        {
            feed.LastReadAt = now;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return null; /* Removed while it was being read. */ }
        }
        return content;
    }

    private static IEnumerable<CalendarEvent> Events(SubscriptionItem item, DateOnly today, bool amounts)
    {
        var description = (amounts ? $"Cost planificat: {item.Cost.ToString("0.00", CultureInfo.InvariantCulture)} {item.Currency}. " : "") + "Nu confirmă efectuarea plății.";
        // A year ahead. The first date is the unpaid one, even if it has passed.
        for (var period = 0; period <= 12; period++)
        {
            var date = SubscriptionSchedule.After(item, period);
            if (period > 0 && date > today.AddYears(1)) break;
            yield return new CalendarEvent($"{item.Id:D}-{date:yyyyMMdd}", date, item.Name, description);
        }
        if (item.TrialEndsOn is { } trial && trial >= today)
            yield return new CalendarEvent($"trial-{item.Id:D}", trial, $"Se încheie proba: {item.Name}", "Ultima zi a perioadei de probă.");
    }
}
