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

/// <summary>Passkeys of the signed-in account. They are an addition: the password is never replaced or removed.</summary>
[ApiController, Authorize, Route("api/account/passkeys")]
public sealed class PasskeysController(AppDbContext db, PasskeyService passkeys, VerificationService verification,
    AccountProof proof, SecurityLog log) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(new
    {
        available = passkeys.Available,
        items = await db.Passkeys.AsNoTracking().Where(p => p.UserId == UserId).OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Name, p.CreatedAt, p.LastUsedAt }).ToListAsync(ct)
    });

    [HttpPost("options"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Options(ProofDto dto, CancellationToken ct)
    {
        if (!passkeys.Available) return NotFound();
        if (await db.Users.FindAsync([UserId], ct) is not { } user) return Unauthorized();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await verification.LockAccountAsync(user);
        if (await proof.FailureAsync(user, dto.CurrentPassword, dto.Code, transaction, ct) is { } failure) return failure;
        if (await FullAsync(ct)) return Full();
        var request = await passkeys.BeginRegistrationAsync(user, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Ok(request);
    }

    [HttpPost, EnableRateLimiting("auth"), RequestSizeLimit(65_536)]
    public async Task<IActionResult> Register(RegisterPasskeyDto dto, CancellationToken ct)
    {
        if (!passkeys.Available) return NotFound();
        if (await db.Users.FindAsync([UserId], ct) is not { } user) return Unauthorized();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await verification.LockAccountAsync(user);
        // Under the lock: a password reset removes open challenges, so an answer that was on its way adds nothing after it.
        if (await passkeys.FinishRegistrationAsync(dto.Id!.Value, UserId, dto.Credential!.Value, ct) is not { } passkey)
        {
            if (transaction is not null) await transaction.CommitAsync(ct); // The challenge is used up.
            return BadRequest(new ProblemDetails { Title = "Cheia de acces nu a putut fi verificată. Încearcă din nou." });
        }
        if (await FullAsync(ct)) return Full();
        if (await db.Passkeys.AnyAsync(p => p.CredentialId == passkey.CredentialId, ct))
            return Conflict(new ProblemDetails { Title = "Această cheie de acces este deja înregistrată." });
        var device = DeviceLabel.From(Request.Headers.UserAgent);
        passkey.Name = dto.Name?.Trim() is { Length: > 0 } name ? name : device.Length > 0 ? device : "Cheie de acces";
        db.Passkeys.Add(passkey);
        var alert = log.Record(user, SecurityEventKind.PasskeyAdded, HttpContext);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        alert();
        return Ok(new { passkey.Id, passkey.Name, passkey.CreatedAt, passkey.LastUsedAt });
    }

    // Removing a passkey only takes access away, so it does not ask for the password.
    [HttpDelete("{id:guid}"), EnableRateLimiting("writes")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        var passkey = await db.Passkeys.Include(p => p.User).SingleOrDefaultAsync(p => p.Id == id && p.UserId == UserId, ct);
        if (passkey is null) return NotFound();
        db.Passkeys.Remove(passkey);
        var alert = log.Record(passkey.User, SecurityEventKind.PasskeyRemoved, HttpContext);
        await db.SaveChangesAsync(ct);
        alert();
        return NoContent();
    }

    private async Task<bool> FullAsync(CancellationToken ct) => await db.Passkeys.CountAsync(p => p.UserId == UserId, ct) >= Passkey.MaximumPerAccount;
    private ConflictObjectResult Full() => Conflict(new ProblemDetails { Title = $"Poți avea maximum {Passkey.MaximumPerAccount} chei de acces. Șterge una pe care nu o mai folosești." });
}

/// <summary>Sign-in with a passkey. The account is found by the credential, so no username is asked for or revealed.</summary>
[ApiController, AllowAnonymous, Route("api/auth/passkey"), EnableRateLimiting("auth")]
public sealed class PasskeySignInController(AppDbContext db, PasskeyService passkeys, VerificationService verification,
    AuthTokenService tokens, BrowserSessions sessions, SecurityLog log) : ControllerBase
{
    [HttpPost("options")]
    public async Task<IActionResult> Options(CancellationToken ct) =>
        passkeys.Available ? Ok(await passkeys.BeginSignInAsync(ct)) : NotFound();

    [HttpPost, RequestSizeLimit(65_536)]
    public async Task<IActionResult> SignIn(PasskeyAnswerDto dto, CancellationToken ct)
    {
        if (!passkeys.Available) return NotFound();
        if (await passkeys.FinishSignInAsync(dto.Id!.Value, dto.Credential!.Value, ct) is not { } passkey) return Rejected();
        var user = passkey.User;
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            await verification.LockAccountAsync(user);
            if (!user.EmailVerified) return Rejected();
            // Saves the counter too. A passkey that was removed or used meanwhile makes this fail.
            var recorded = await log.RecordSignInAsync(user, HttpContext, ct);
            var writeCookies = await sessions.CreateAsync(user, HttpContext, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            writeCookies(); recorded();
        }
        catch (DbUpdateConcurrencyException) { return Rejected(); }
        return Ok(new UserResponseDto { Username = user.Username, AccountContext = tokens.AccountContext(user.Id) });
    }

    private UnauthorizedObjectResult Rejected() => Unauthorized(new ProblemDetails
        { Title = "Cheia de acces nu este valabilă pentru niciun cont. Folosește parola sau încearcă din nou." });
}
