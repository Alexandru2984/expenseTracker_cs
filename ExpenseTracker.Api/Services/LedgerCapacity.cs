using ExpenseTracker.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>Bounds the ledger of an account. The caller holds the account lock, see SubscriptionCapacity.</summary>
public static class LedgerCapacity
{
    public const int Maximum = 20_000;

    public static async Task<int> RemainingAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
        Math.Max(0, Maximum - await db.Ledger.CountAsync(e => e.UserId == userId, ct));
}
