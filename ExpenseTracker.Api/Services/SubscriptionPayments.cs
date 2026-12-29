using System.Security.Cryptography;
using System.Text;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>Records subscription payments in the ledger and moves the due date with them.</summary>
public sealed class SubscriptionPayments(AppDbContext db, TimeProvider clock, ILogger<SubscriptionPayments> logger)
{
    // A longer gap means the account was away; the owner decides what was really paid.
    private const int MaximumCatchUp = 24;

    public static LedgerEntry Entry(SubscriptionItem item, Guid id, DateOnly paidOn, decimal amount, string note = "") => new()
    {
        Id = id, UserId = item.UserId, SubscriptionId = item.Id, Kind = LedgerKind.Expense, Title = item.Name, Amount = amount,
        Currency = item.Currency.ToUpperInvariant(), Category = item.Category, CategoryKey = CategoryKey.OrUncategorized(item.Category),
        OccurredOn = paidOn, Note = note
    };

    /// <summary>The same payment always gets the same id, so a repeated run cannot record it twice.</summary>
    public static Guid AutomaticId(Guid subscriptionId, DateOnly dueOn) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"automatic-payment:v1:{subscriptionId:N}:{dueOn:yyyy-MM-dd}")).AsSpan(0, 16));

    /// <summary>Records due payments of subscriptions that have automatic recording on. Returns how many.</summary>
    public async Task<int> RecordDueAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var due = await db.Subscriptions.AsNoTracking()
            .Where(s => s.AutoRecord && s.IsActive && s.NextBillingDate <= today)
            .OrderBy(s => s.NextBillingDate).ThenBy(s => s.Id).Take(200).Select(s => new { s.Id, s.UserId }).ToListAsync(ct);
        var recorded = 0;
        foreach (var row in due)
        {
            try { recorded += await RecordDueAsync(row.UserId, row.Id, today, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad row must not stop the others; the next run tries it again.
                logger.LogError(ex, "Recording due payments failed for subscription {SubscriptionId}", row.Id);
            }
            db.ChangeTracker.Clear();
        }
        return recorded;
    }

    private async Task<int> RecordDueAsync(Guid userId, Guid id, DateOnly today, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await SubscriptionCapacity.LockAsync(db, userId);
        // Read again under the lock: the owner may have paid, paused or deleted it meanwhile.
        var item = await db.Subscriptions.SingleOrDefaultAsync(s => s.Id == id && s.AutoRecord && s.IsActive && s.NextBillingDate <= today, ct);
        if (item is null) return 0;
        var room = await LedgerCapacity.RemainingAsync(db, userId, ct);
        var recorded = 0;
        for (var i = 0; i < MaximumCatchUp && item.NextBillingDate <= today; i++)
        {
            var entryId = AutomaticId(item.Id, item.NextBillingDate);
            if (item.Cost > 0 && !await db.Ledger.AnyAsync(e => e.UserId == userId && e.Id == entryId, ct))
            {
                if (recorded >= room) break;
                db.Ledger.Add(Entry(item, entryId, item.NextBillingDate, item.Cost));
                recorded++;
            }
            SubscriptionSchedule.Advance(item);
        }
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return recorded;
    }
}

public sealed class SubscriptionPaymentWorker(IServiceScopeFactory scopes, ILogger<SubscriptionPaymentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<SubscriptionPayments>().RecordDueAsync(stoppingToken);
                if (count > 0) logger.LogInformation("Recorded {Count} automatic subscription payments", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError("Subscription payment worker failed: {ExceptionType}", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
