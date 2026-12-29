using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Periodically purges expired refresh tokens and old verification codes so those
/// tables don't grow unbounded. Revoked tokens are kept for a short retention window
/// (for auditing). So are all codes, because the rows of the last 24 hours bound the
/// emails of an account. Also removes old security events and registrations that were
/// never confirmed. Runs on startup and then once a day.
/// </summary>
public class TokenCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private static readonly TimeSpan UnconfirmedRetention = TimeSpan.FromDays(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TokenCleanupService> _logger;

    public TokenCleanupService(IServiceScopeFactory scopeFactory, ILogger<TokenCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Token cleanup failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task CleanupAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var now = DateTime.UtcNow;
        var cutoff = now - Retention;

        var tokens = await db.RefreshTokens
            .Where(t => t.ExpiresAt < now || (t.RevokedAt != null && t.RevokedAt < cutoff))
            .ExecuteDeleteAsync(ct);

        var codes = await db.VerificationCodes
            .Where(c => c.CreatedAt < cutoff)
            .ExecuteDeleteAsync(ct);
        await db.MfaLoginChallenges.Where(c=>c.ExpiresAt<now||(c.ConsumedAt!=null&&c.ConsumedAt<cutoff)).ExecuteDeleteAsync(ct);
        await db.PasskeyChallenges.Where(c => c.ExpiresAt < now).ExecuteDeleteAsync(ct);
        await db.Users.Where(u=>u.MfaPendingExpiresAt<now).ExecuteUpdateAsync(set=>set
            .SetProperty(u=>u.MfaPendingSecret,(string?)null).SetProperty(u=>u.MfaSetupId,(Guid?)null)
            .SetProperty(u=>u.MfaPendingExpiresAt,(DateTime?)null).SetProperty(u=>u.MfaSetupAttempts,0),ct);

        await db.SecurityEvents.Where(e => e.OccurredAt < now - SecurityLog.Retention).ExecuteDeleteAsync(ct);

        // A registration that was never confirmed could not sign in, so it holds no data: only a username
        // and an address that somebody else may need. The other conditions guard that assumption.
        var abandonedBefore = now - UnconfirmedRetention;
        var abandoned = await db.Users
            .Where(u => !u.EmailVerified && !u.MfaEnabled && u.CreatedAt < abandonedBefore
                && (u.VerificationEmailSentAt == null || u.VerificationEmailSentAt < abandonedBefore)
                && !db.RefreshTokens.Any(t => t.UserId == u.Id) && !db.SecurityEvents.Any(e => e.UserId == u.Id && e.Kind == SecurityEventKind.SignIn)
                && !db.Subscriptions.Any(s => s.UserId == u.Id) && !db.Budgets.Any(b => b.UserId == u.Id)
                && !db.SavingsGoals.Any(g => g.UserId == u.Id))
            .ExecuteDeleteAsync(ct);

        if (tokens > 0 || codes > 0 || abandoned > 0)
            _logger.LogInformation(
                "Cleanup removed {Tokens} refresh tokens, {Codes} verification codes and {Accounts} unconfirmed registrations.",
                tokens, codes, abandoned);
    }
}
