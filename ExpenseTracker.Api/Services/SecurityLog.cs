using System.Security.Cryptography;
using System.Text;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>Records account security events and emails the owner about the ones that can mean a takeover.</summary>
public sealed class SecurityLog(AppDbContext db, AccountEmailQueue emails, IConfiguration config)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(180);

    /// <summary>
    /// Adds the event to the caller's unit of work and returns the action that sends the email, to run
    /// after the commit. <paramref name="recipient"/> replaces the current address after an email change.
    /// </summary>
    public Action Record(User user, SecurityEventKind kind, HttpContext http, string? recipient = null)
    {
        var entry = new SecurityEvent { UserId = user.Id, Kind = kind, Device = DeviceLabel.From(http.Request.Headers.UserAgent) };
        db.SecurityEvents.Add(entry);
        var to = recipient ?? (user.EmailVerified ? user.Email : null);
        return to is null || !SecurityAlerts.IsAlert(kind) ? () => { }
            : () => emails.Alert(new SecurityAlert(kind, to, user.Username, entry.Device, entry.OccurredAt));
    }

    /// <summary>
    /// Records a sign-in. A browser that has signed in before holds a cookie that proves it; without
    /// one the owner gets an email. The very first recorded sign-in of an account is never "new".
    /// </summary>
    public async Task<Action> RecordSignInAsync(User user, HttpContext http, CancellationToken ct = default)
    {
        var secure = http.Request.IsHttps;
        var proof = Hmac("known-browser", user.Id);
        var cookie = AuthTokenService.CookieName("known_" + Hmac("known-browser-name", user.Id)[..16], secure);
        var known = http.Request.Cookies[cookie] is { } value
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(proof));
        var first = !known && !await db.SecurityEvents.AnyAsync(e => e.UserId == user.Id
            && (e.Kind == SecurityEventKind.SignIn || e.Kind == SecurityEventKind.NewBrowserSignIn), ct);
        var alert = Record(user, known || first ? SecurityEventKind.SignIn : SecurityEventKind.NewBrowserSignIn, http);
        return () =>
        {
            http.Response.Cookies.Append(cookie, proof, new CookieOptions
            {
                HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromDays(365)
            });
            alert();
        };
    }

    private string Hmac(string purpose, Guid userId) => Convert.ToHexString(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(config["Jwt:Secret"]!), Encoding.UTF8.GetBytes($"{purpose}:v1:{userId:N}")));
}

public sealed record SecurityAlert(SecurityEventKind Kind, string Email, string Username, string Device, DateTime OccurredAt);

public static class SecurityAlerts
{
    public static bool IsAlert(SecurityEventKind kind) => Sentence(kind) is not null;

    // Blocked sign-ins are only listed: strangers can cause them, and they must not be able to cause emails.
    private static string? Sentence(SecurityEventKind kind) => kind switch
    {
        SecurityEventKind.NewBrowserSignIn => "Cineva s-a conectat la contul tău dintr-un browser nou.",
        SecurityEventKind.PasswordChanged => "Parola contului tău a fost schimbată.",
        SecurityEventKind.PasswordReset => "Parola contului tău a fost resetată cu un cod primit pe email. Dispozitivele conectate, cheile de acces și linkul de calendar au fost revocate.",
        SecurityEventKind.EmailChanged => "Adresa de email a contului tău a fost schimbată. Mesajele următoare ajung la noua adresă.",
        SecurityEventKind.MfaEnabled => "Autentificarea în doi pași a fost activată.",
        SecurityEventKind.MfaDisabled => "Autentificarea în doi pași a fost dezactivată.",
        SecurityEventKind.FinanceTokenCreated => "A fost creat un token care poate citi abonamentele din contul tău.",
        SecurityEventKind.PasskeyAdded => "A fost adăugată o cheie de acces. Cu ea se intră în cont fără parolă.",
        SecurityEventKind.PasskeyRemoved => "O cheie de acces a fost ștearsă din contul tău.",
        SecurityEventKind.CalendarLinkCreated => "A fost creat un link privat prin care se poate citi calendarul plăților tale.",
        _ => null
    };

    public static (string Subject, string Text) Compose(SecurityAlert alert)
    {
        var when = alert.OccurredAt.ToString("dd.MM.yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var device = alert.Device.Length > 0 ? $" Dispozitiv: {alert.Device}." : "";
        return ("Activitate în contul tău — Expense Tracker",
            $"Cont: {alert.Username}. {Sentence(alert.Kind)}\n\nMoment: {when} UTC.{device}\n\n"
            + "Dacă ai fost tu, nu trebuie să faci nimic. Altfel schimbă parola imediat și deconectează toate dispozitivele din Setări cont.");
    }
}
