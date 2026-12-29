using System.Security.Claims;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Dtos;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Controllers;

/// <summary>The private calendar link: created by the owner, read by calendar programs that cannot sign in.</summary>
[ApiController, Authorize, Route("api/account/calendar-feed")]
public sealed class CalendarFeedController(AppDbContext db, CalendarFeeds feeds, VerificationService verification,
    AccountProof proof, SecurityLog log) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var feed = await db.CalendarFeeds.AsNoTracking().SingleOrDefaultAsync(f => f.UserId == UserId, ct);
        return Ok(new { active = feed is not null, includeAmounts = feed?.IncludeAmounts ?? false, createdAt = feed?.CreatedAt, lastReadAt = feed?.LastReadAt });
    }

    /// <summary>Creates the link, or replaces it: the previous one stops working. The key is shown only here.</summary>
    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Create(CreateCalendarFeedDto dto, CancellationToken ct)
    {
        if (await db.Users.FindAsync([UserId], ct) is not { } user) return Unauthorized();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await verification.LockAccountAsync(user);
        if (await proof.FailureAsync(user, dto.CurrentPassword, dto.Code, transaction, ct) is { } failure) return failure;
        var feed = await db.CalendarFeeds.SingleOrDefaultAsync(f => f.UserId == UserId, ct);
        if (feed is null) db.CalendarFeeds.Add(feed = new CalendarFeed { UserId = UserId });
        var key = CalendarFeeds.NewKey();
        (feed.KeyHash, feed.IncludeAmounts, feed.CreatedAt, feed.LastReadAt) = (CalendarFeeds.Hash(key), dto.IncludeAmounts, DateTime.UtcNow, null);
        var alert = log.Record(user, SecurityEventKind.CalendarLinkCreated, HttpContext);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        alert();
        return Ok(new { path = $"/api/calendar.ics?key={key}" });
    }

    [HttpDelete, EnableRateLimiting("writes")]
    public async Task<IActionResult> Remove(CancellationToken ct)
    {
        var feed = await db.CalendarFeeds.SingleOrDefaultAsync(f => f.UserId == UserId, ct);
        if (feed is not null) { db.CalendarFeeds.Remove(feed); await db.SaveChangesAsync(ct); }
        return NoContent();
    }

    // The key is in the query string because request logs keep only the path.
    [HttpGet("/api/calendar.ics"), AllowAnonymous]
    public async Task<IActionResult> Read([FromQuery] string? key, CancellationToken ct) =>
        key is { Length: 43 } && await feeds.ReadAsync(key, ct) is { } calendar ? File(calendar, "text/calendar; charset=utf-8") : NotFound();
}
