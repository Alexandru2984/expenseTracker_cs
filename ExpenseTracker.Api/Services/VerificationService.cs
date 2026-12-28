using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Issues and verifies single-use, hashed email codes. Shared by the auth and
/// account flows. Guessing is ruled out by the size of the code (50 bits, one hour),
/// not by an attempt cap: anybody can enter wrong codes for any account, so a cap
/// would let strangers cancel a recovery. Emails are bounded per account.
/// </summary>
public class VerificationService
{
    public const int TtlMinutes = 60;
    private const int CodeLength = 10;
    // Crockford base32: no I, L, O or U.
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly AppDbContext _db;
    private readonly EmailService _email;
    private readonly AuthTokenService _tokens;

    public VerificationService(AppDbContext db, EmailService email, AuthTokenService tokens)
    {
        _db = db;
        _email = email;
        _tokens = tokens;
    }

    // Save with the caller's credential update to invalidate codes for old credentials.
    public async Task InvalidateAllAsync(Guid userId)
    {
        var codes = await _db.VerificationCodes
            .Where(c => c.UserId == userId && c.ConsumedAt == null).ToListAsync();
        foreach (var entry in codes) entry.ConsumedAt = DateTime.UtcNow;
        var user = await _db.Users.FindAsync(userId);
        if (user is not null) { user.PendingEmail = null; MfaService.ClearSetup(user); }
    }

    public const int EmailCooldownSeconds = 60;

    /// <summary>
    /// Wait after the n-th email of the last 24 hours. A new code never resets it. The longest
    /// wait stays below the lifetime of a code, so the owner always has a usable one in the inbox.
    /// </summary>
    private static int Cooldown(int sent) => sent switch { <= 3 => EmailCooldownSeconds, 4 => 300, 5 => 900, _ => 1800 };

    public async Task<int> RetryAfterAsync(User user, VerificationPurpose purpose, DateTime now)
    {
        // Changing the address needs a session, so strangers must not be able to use up its emails.
        var authenticated = purpose == VerificationPurpose.EmailChange;
        var since = now.AddHours(-24);
        var sent = await _db.VerificationCodes
            .Where(c => c.UserId == user.Id && c.CreatedAt > since && (c.Purpose == VerificationPurpose.EmailChange) == authenticated)
            .Select(c => c.CreatedAt).ToListAsync();
        var next = user.VerificationEmailSentAt?.AddSeconds(EmailCooldownSeconds) ?? DateTime.MinValue;
        if (sent.Count > 0 && sent.Max().AddSeconds(Cooldown(sent.Count)) is var budget && budget > next) next = budget;
        return Math.Max(0, (int)Math.Ceiling((next - now).TotalSeconds));
    }

    /// <summary>What the user typed, without separators and with look-alike characters resolved.</summary>
    public static string Normalize(string code) => new string(code.Where(char.IsAsciiLetterOrDigit).ToArray())
        .ToUpperInvariant().Replace('I', '1').Replace('L', '1').Replace('O', '0');

    // All credential/session mutations take the user lock before token/code
    // locks. This avoids deadlocks and closes stale-password session races.
    public async Task LockAccountAsync(User user)
    {
        if (!_db.Database.IsRelational()) return;
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("Account lock requires a transaction.");
        var fresh = (await _db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\" = {user.Id} FOR UPDATE")
            .AsNoTracking().ToListAsync()).SingleOrDefault()
            ?? throw new DbUpdateConcurrencyException("Account no longer exists.");
        if (_tokens.CredentialStamp(user) != _tokens.CredentialStamp(fresh))
            throw new DbUpdateConcurrencyException("Credentials changed during the request.");
        _db.Entry(user).CurrentValues.SetValues(fresh);
        _db.Entry(user).OriginalValues.SetValues(fresh);
    }

    /// <summary>Atomically claims a per-account email slot, shared by every purpose and IP.</summary>
    public async Task<VerificationIssueResult> IssueAsync(User user, VerificationPurpose purpose, string? pendingEmail = null)
    {
        // The row lock serializes requests across workers/instances. SMTP is sent
        // after commit, so a slow mail server never holds a database lock open.
        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync() : null;
        await LockAccountAsync(user);
        var now = DateTime.UtcNow;
        var retry = await RetryAfterAsync(user, purpose, now);
        if (retry > 0) return new(false, retry, null);
        var recipient = purpose == VerificationPurpose.EmailChange ? pendingEmail : user.Email;
        if (string.IsNullOrWhiteSpace(recipient)) return new(false, 0, null);
        if (purpose == VerificationPurpose.EmailVerification && user.EmailVerified) return new(false, 0, null);
        var occupiedBy = purpose == VerificationPurpose.EmailChange
            ? await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == recipient && u.Id != user.Id) : null;
        if (purpose == VerificationPurpose.EmailChange)
        {
            user.PendingEmail = recipient;
            var prior = await _db.VerificationCodes
                .Where(c => c.UserId == user.Id && c.Purpose == purpose && c.ConsumedAt == null).ToListAsync();
            foreach (var entry in prior) entry.ConsumedAt = now;
        }
        // Codes that anybody can request do not cancel the earlier ones, or strangers could keep cancelling them.
        var code = RandomNumberGenerator.GetString(Alphabet, CodeLength);
        var expires = now.AddMinutes(TtlMinutes);
        _db.VerificationCodes.Add(new VerificationCode
        {
            UserId = user.Id, Purpose = purpose, CodeHash = _tokens.HashVerificationCode(user, purpose, code),
            ExpiresAt = expires, CreatedAt = now
        });
        user.VerificationEmailSentAt = now;
        await _db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        // The person asking learns nothing; the owner of an address that is already in use gets a notice instead of a code.
        if (occupiedBy is not null || purpose == VerificationPurpose.RegistrationNotice)
            await _email.SendAccountExistsAsync(recipient, (occupiedBy ?? user).Username);
        else
            await _email.SendCodeAsync(recipient, $"{code[..5]}-{code[5..]}", purpose);
        return new(true, EmailCooldownSeconds, expires);
    }

    /// <summary>Accepts any unexpired code of this purpose once; success also ends the others.</summary>
    public async Task<bool> ConsumeAsync(User user, VerificationPurpose purpose, string code)
    {
        var now = DateTime.UtcNow;
        var open = await _db.VerificationCodes
            .Where(c => c.UserId == user.Id && c.Purpose == purpose && c.ConsumedAt == null && c.ExpiresAt > now)
            .ToListAsync();
        var hash = Encoding.UTF8.GetBytes(_tokens.HashVerificationCode(user, purpose, Normalize(code)));
        if (!open.Any(c => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(c.CodeHash), hash)))
            return false;

        // ConsumedAt is a concurrency token: of two simultaneous requests with this code only one saves.
        foreach (var entry in open) entry.ConsumedAt = now;
        try
        {
            await _db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return false;
        }
    }
}

public sealed record VerificationIssueResult(bool Sent, int RetryAfterSeconds, DateTime? ExpiresAt);
