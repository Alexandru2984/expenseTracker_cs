using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Dtos;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;

namespace ExpenseTracker.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AccountController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuthTokenService _tokens;
    private readonly VerificationService _verification;
    private readonly AccountProof _proof;
    private readonly BrowserSessions _sessions;
    private readonly SecurityLog _log;

    public AccountController(AppDbContext db, AuthTokenService tokens, VerificationService verification, AccountProof proof,
        BrowserSessions sessions, SecurityLog log)
    {
        _db = db;
        _tokens = tokens;
        _verification = verification;
        _proof = proof;
        _sessions = sessions;
        _log = log;
    }

    private Guid GetUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions(CancellationToken ct)
    {
        var userId = GetUserId();
        Guid.TryParse(User.FindFirstValue("session_id"), out var currentId);
        var now = DateTime.UtcNow;
        var sessions = await _db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now && !t.TokenHash.StartsWith("finance:"))
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.Id, t.CreatedAt, t.StartedAt, t.Device, t.ExpiresAt, isCurrent = t.Id == currentId }).Take(100).ToListAsync(ct);
        return Ok(sessions);
    }

    [HttpDelete("sessions/{id:guid}"), EnableRateLimiting("writes")]
    public async Task<IActionResult> RevokeSession(Guid id, CancellationToken ct)
    {
        var userId = GetUserId();
        var session = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId
            && !t.TokenHash.StartsWith("finance:"), ct);
        if (session is null) return NotFound();
        session.RevokedAt ??= DateTime.UtcNow;
        session.WasRotated = false;
        await _db.SaveChangesAsync(ct);
        if (User.FindFirstValue("session_id") == id.ToString()) _tokens.ClearAuthCookies(Response, Request.IsHttps);
        return NoContent();
    }

    // GET /api/account
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();

        var now = DateTime.UtcNow;
        var pendingExpiry = await _db.VerificationCodes.Where(c => c.UserId == user.Id
            && c.Purpose == VerificationPurpose.EmailChange && c.ConsumedAt == null && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt).Select(c => (DateTime?)c.ExpiresAt).FirstOrDefaultAsync();
        return Ok(new AccountDto
        {
            Username = user.Username,
            Email = user.Email,
            EmailVerified = user.EmailVerified,
            MfaEnabled = user.MfaEnabled,
            PendingEmail = user.PendingEmail,
            PendingEmailExpiresAt = pendingExpiry,
            EmailRetryAfterSeconds = await _verification.RetryAfterAsync(user, VerificationPurpose.EmailChange, now),
            CreatedAt = user.CreatedAt
        });
    }

    // POST /api/account/change-password
    [HttpPost("change-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto, CancellationToken ct)
    {
        if (Encoding.UTF8.GetByteCount(dto.NewPassword) > 72)
            return BadRequest(new ProblemDetails
            {
                Title = "Parolă invalidă.",
                Detail = "Parola depășește limita de 72 de octeți UTF-8."
            });

        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();

        await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync(ct) : null;
        await _verification.LockAccountAsync(user);
        if (await _proof.FailureAsync(user, dto.CurrentPassword, dto.Code, transaction, ct) is { } failure) return failure;
        user.PasswordHash = PasswordRules.Hash(dto.NewPassword, user.MfaEnabled);
        LoginProtection.Reset(user);
        await _verification.InvalidateAllAsync(user.Id);

        // Invalidate every existing session, then re-issue one for this device.
        await RevokeAllSessionsAsync(user.Id);
        var alert = _log.Record(user, SecurityEventKind.PasswordChanged, HttpContext);
        await _db.SaveChangesAsync(ct);
        var writeCookies = await _sessions.CreateAsync(user, HttpContext, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        writeCookies();
        alert();

        return Ok(new { message = "Parola a fost schimbată. Celelalte sesiuni au fost deconectate." });
    }

    // Request a change without replacing the current verified inbox or sessions.
    [HttpPost("change-email")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangeEmail([FromBody] ChangeEmailDto dto, CancellationToken ct)
    {
        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();

        var email = dto.Email.Trim().ToLowerInvariant();
        await using (var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync(ct) : null)
        {
            await _verification.LockAccountAsync(user);
            // Checked before the proof, so a request that is too early does not use up an MFA code.
            var wait = await _verification.RetryAfterAsync(user, VerificationPurpose.EmailChange, DateTime.UtcNow);
            if (wait > 0) return TooEarly(wait);
            if (await _proof.FailureAsync(user, dto.CurrentPassword, dto.Code, transaction, ct) is { } failure) return failure;
            await _db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        if (email == user.Email)
            return BadRequest(new ProblemDetails { Title = "Introdu o adresă de email diferită." });

        // An address in use gets a notice instead of a code; the answer here is the same.
        var issued = await _verification.IssueAsync(user, VerificationPurpose.EmailChange, email);
        if (!issued.Sent) return TooEarly(issued.RetryAfterSeconds);
        return Ok(new { message = "Cod trimis la noua adresă. Adresa curentă rămâne valabilă până la confirmare.",
            pendingEmail = user.PendingEmail, expiresAt = issued.ExpiresAt, retryAfterSeconds = issued.RetryAfterSeconds });
    }

    private ObjectResult TooEarly(int seconds)
    {
        Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return StatusCode(429, new ProblemDetails { Status = 429, Title = "Așteaptă înainte de a cere alt cod.",
            Detail = $"Poți cere un nou cod peste {seconds} secunde." });
    }

    [HttpPost("confirm-email-change"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ConfirmEmailChange([FromBody] ConfirmEmailChangeDto dto)
    {
        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();
        await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync() : null;
        await _verification.LockAccountAsync(user);
        if (string.IsNullOrEmpty(user.PendingEmail))
            return BadRequest(new ProblemDetails { Title = "Nu există o schimbare de email în așteptare." });
        if (!await _verification.ConsumeAsync(user, VerificationPurpose.EmailChange, dto.Code))
        {
            if (transaction is not null) await transaction.CommitAsync();
            return BadRequest(new ProblemDetails { Title = "Cod greșit sau expirat. Cere un cod nou." });
        }
        // Only after the code: it proves access to the inbox, so this says nothing to anybody else.
        if (await _db.Users.AnyAsync(u => u.Email == user.PendingEmail && u.Id != user.Id))
        {
            if (transaction is not null) await transaction.CommitAsync();
            return Conflict(new ProblemDetails { Title = "Adresa a fost ocupată între timp. Alege alta." });
        }
        var previousEmail = user.EmailVerified ? user.Email : null;
        user.Email = user.PendingEmail;
        user.EmailVerified = true;
        await NotificationContent.DisableForEmailChange(_db, user.Id);
        await _verification.InvalidateAllAsync(user.Id);
        await RevokeAllSessionsAsync(user.Id);
        try
        {
            // The previous address gets the alert: only its owner can tell whether this was a takeover.
            var alert = _log.Record(user, SecurityEventKind.EmailChanged, HttpContext, previousEmail);
            await _db.SaveChangesAsync();
            var writeCookies = await _sessions.CreateAsync(user, HttpContext);
            if (transaction is not null) await transaction.CommitAsync();
            writeCookies();
            alert();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Users_Email" })
        {
            if (transaction is not null) await transaction.RollbackAsync();
            return Conflict(new ProblemDetails { Title = "Adresa a fost ocupată între timp. Alege alta." });
        }
        return Ok(new { message = "Noua adresă a fost confirmată. Celelalte sesiuni și tokenurile Finance au fost revocate." });
    }

    [HttpDelete("pending-email"), EnableRateLimiting("writes")]
    public async Task<IActionResult> CancelEmailChange()
    {
        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();
        await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync() : null;
        await _verification.LockAccountAsync(user);
        user.PendingEmail = null;
        var codes = await _db.VerificationCodes.Where(c => c.UserId == user.Id
            && c.Purpose == VerificationPurpose.EmailChange && c.ConsumedAt == null).ToListAsync();
        foreach (var code in codes) code.ConsumedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return NoContent();
    }

    /// <summary>The newest security events of the account, at most 50.</summary>
    [HttpGet("security-events")]
    public async Task<IActionResult> SecurityEvents(CancellationToken ct)
    {
        var userId = GetUserId();
        return Ok(await _db.SecurityEvents.AsNoTracking().Where(e => e.UserId == userId)
            .OrderByDescending(e => e.OccurredAt).ThenBy(e => e.Id).Take(50)
            .Select(e => new { e.Id, e.Kind, e.Device, e.OccurredAt }).ToListAsync(ct));
    }

    // POST /api/account/logout-all — revokes every session for the user
    [HttpPost("logout-all"), EnableRateLimiting("writes")]
    public async Task<IActionResult> LogoutAll()
    {
        var user = await _db.Users.FindAsync(GetUserId());
        if (user is null) return Unauthorized();
        await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync() : null;
        await _verification.LockAccountAsync(user);
        await RevokeAllSessionsAsync(user.Id);
        _log.Record(user, SecurityEventKind.SignedOutEverywhere, HttpContext);
        await _db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        _tokens.ClearAuthCookies(Response, Request.IsHttps);
        return NoContent();
    }

    private async Task RevokeAllSessionsAsync(Guid userId)
    {
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && (t.RevokedAt == null || t.WasRotated))
            .ToListAsync();
        foreach (var t in tokens) { t.RevokedAt ??= DateTime.UtcNow; t.WasRotated = false; }
    }
}
