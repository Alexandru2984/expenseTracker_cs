using System.Security.Cryptography;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore.Storage;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Proof of identity for sensitive changes inside a session: the password, plus an MFA code when
/// MFA is on. Failures count toward the same account-wide backoff as failed logins, so a stolen
/// session cannot be used to guess the password.
/// </summary>
public sealed class AccountProof(AppDbContext db, MfaService mfa, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// The caller holds the account lock and passes its transaction. Returns null on success, and the
    /// caller saves. A failure is committed here and returned as the response.
    /// </summary>
    public async Task<IActionResult?> FailureAsync(User user, string password, string? code,
        IDbContextTransaction? transaction, CancellationToken ct)
    {
        if (LoginProtection.IsBlocked(user, Now))
            return Problem(400, "Parolă sau cod incorect. Așteaptă înainte de a reîncerca.");
        var valid = PasswordRules.Verify(password, user.PasswordHash);
        try
        {
            if (valid && user.MfaEnabled) valid = !string.IsNullOrWhiteSpace(code) && await mfa.Proof(user, code, ct);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Problem(503, "Autentificatorul este indisponibil. Poți folosi un cod de recuperare MFA.");
        }
        if (valid)
        {
            LoginProtection.Reset(user);
            return null;
        }
        LoginProtection.Fail(user, Now);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Problem(400, user.MfaEnabled
            ? "Parolă sau cod MFA incorect, expirat ori deja folosit."
            : "Parola curentă este incorectă.");
    }

    private static ObjectResult Problem(int status, string title) =>
        new(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };
}
