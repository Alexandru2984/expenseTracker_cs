using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>Creates browser sessions. Every sign-in, credential change and refresh goes through here.</summary>
public sealed class BrowserSessions(AppDbContext db, AuthTokenService tokens)
{
    /// <summary>
    /// Saves the session and returns the action that writes its cookies, for the caller to run after the
    /// commit. A refresh passes the session it replaces, so rotation never extends the absolute lifetime.
    /// </summary>
    public async Task<Action> CreateAsync(User user, HttpContext http, CancellationToken ct = default, RefreshToken? replaced = null)
    {
        var now = DateTime.UtcNow;
        var startedAt = replaced?.StartedAt ?? now;
        var (raw, hash, expiresAt) = tokens.CreateRefreshToken();
        var latest = startedAt.AddDays(tokens.SessionMaxDays);
        if (expiresAt > latest) expiresAt = latest;
        var session = new RefreshToken
        {
            UserId = user.Id, TokenHash = hash, ExpiresAt = expiresAt, CreatedAt = now, StartedAt = startedAt,
            Device = DeviceLabel.From(http.Request.Headers.UserAgent)
        };
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync(ct);
        var (access, accessExpiresAt) = tokens.CreateAccessToken(user, session.Id);
        return () => tokens.WriteAuthCookies(http.Response, http.Request.IsHttps, access, accessExpiresAt, raw, expiresAt);
    }
}
