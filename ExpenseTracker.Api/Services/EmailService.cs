using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Sends transactional email (verification / password-reset codes) over SMTP,
/// configured from Smtp:* settings (mailcow in production). When no SMTP host is
/// configured the code is logged at Warning level instead, so local dev works
/// without a mail server.
/// </summary>
public class EmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    private readonly IHostEnvironment? _environment;

    public EmailService(IConfiguration config, ILogger<EmailService> logger, IHostEnvironment? environment = null)
    {
        _config = config;
        _logger = logger;
        _environment = environment;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_config["Smtp:Host"]);

    /// <summary>Somebody used this address on the site; its owner already has an account.</summary>
    public Task SendAccountExistsAsync(string toEmail, string username)
    {
        var text = $"Cineva a încercat să folosească această adresă pentru un cont Expense Tracker. Ai deja contul „{username}” cu ea."
            + " Dacă ai fost tu, conectează-te sau folosește „Am uitat parola”. Altfel poți ignora acest email: contul tău nu s-a schimbat.";
        return SendAsync(toEmail, "Ai deja un cont — Expense Tracker", text, $"""
            <div style="font-family:system-ui,Segoe UI,Arial,sans-serif;max-width:480px;margin:0 auto;padding:24px;color:#111">
              <h2 style="margin:0 0 8px">Expense Tracker</h2>
              <p style="color:#555;font-size:14px">{System.Net.WebUtility.HtmlEncode(text)}</p>
            </div>
            """);
    }

    public Task SendSecurityAlertAsync(SecurityAlert alert)
    {
        var (subject, text) = SecurityAlerts.Compose(alert);
        var html = string.Concat(text.Split("\n\n").Select(paragraph =>
            $"<p style=\"color:#333;font-size:15px;line-height:1.5\">{System.Net.WebUtility.HtmlEncode(paragraph)}</p>"));
        return SendAsync(alert.Email, subject, text, $"""
            <div style="font-family:system-ui,Segoe UI,Arial,sans-serif;max-width:480px;margin:0 auto;padding:24px;color:#111">
              <h2 style="margin:0 0 8px">Expense Tracker</h2>
              {html}
            </div>
            """);
    }

    public Task SendCodeAsync(string toEmail, string code, VerificationPurpose purpose)
    {
        var (subject, intro) = purpose switch
        {
            VerificationPurpose.PasswordReset =>
                ("Cod resetare parolă — Expense Tracker",
                 "Ai cerut resetarea parolei. Folosește codul de mai jos pentru a continua."),
            VerificationPurpose.EmailChange =>
                ("Confirmă noua adresă de email — Expense Tracker",
                 "Ai cerut schimbarea adresei de email. Confirmă noua adresă cu acest cod; adresa curentă rămâne valabilă până la confirmare."),
            _ =>
                ("Cod verificare cont — Expense Tracker",
                 "Bine ai venit! Confirmă-ți adresa de email folosind codul de mai jos."),
        };

        if (!IsConfigured && _environment?.IsDevelopment() == true)
            _logger.LogWarning("Development verification code: {Code}", code);
        return SendAsync(toEmail, subject,
            $"{intro}\n\nCod: {code}\n\nCodul expiră în {VerificationService.TtlMinutes} de minute.", BuildHtml(intro, code));
    }

    private async Task SendAsync(string toEmail, string subject, string text, string html)
    {
        if (!IsConfigured)
        {
            if (_environment?.IsProduction() == true)
                throw new InvalidOperationException("SMTP is required in Production.");
            return;
        }

        var fromAddress = _config["Smtp:From"] ?? _config["Smtp:User"]!;
        var fromName = _config["Smtp:FromName"] ?? "Expense Tracker";

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(fromName, fromAddress));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new BodyBuilder
        {
            HtmlBody = html,
            TextBody = text
        }.ToMessageBody();

        var host = _config["Smtp:Host"]!;
        var port = _config.GetValue<int?>("Smtp:Port") ?? 587;
        var useStartTls = _config.GetValue<bool?>("Smtp:UseStartTls") ?? true;
        var socketOption = useStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect;

        using var client = new SmtpClient { Timeout = 20_000 };
        await client.ConnectAsync(host, port, socketOption);

        var user = _config["Smtp:User"];
        var pass = _config["Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(user))
            await client.AuthenticateAsync(user, pass ?? string.Empty);

        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }

    private static string BuildHtml(string intro, string code) => $"""
        <div style="font-family:system-ui,Segoe UI,Arial,sans-serif;max-width:480px;margin:0 auto;padding:24px;color:#111">
          <h2 style="margin:0 0 8px">Expense Tracker</h2>
          <p style="color:#555;font-size:14px">{intro}</p>
          <div style="font-size:28px;font-weight:800;letter-spacing:4px;background:#f4f4f5;border-radius:12px;padding:18px;text-align:center;margin:18px 0">{code}</div>
          <p style="color:#888;font-size:12px">Codul expiră în {VerificationService.TtlMinutes} de minute. Dacă nu ai cerut tu acest cod, ignoră acest email.</p>
        </div>
        """;
}
