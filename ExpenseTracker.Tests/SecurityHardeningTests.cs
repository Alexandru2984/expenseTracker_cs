using ExpenseTracker.Api.Infrastructure;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ExpenseTracker.Tests;

[Collection("Api")]
public class SecurityHardeningTests(TestApiFactory factory)
{
    private const string Password = "hardening-current-secret";
    private const string Recovery = "ABCDE-F1234-56789-ABCDE";

    private async Task<(HttpClient client, Guid id)> Account(bool mfa = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Username = "hard_" + Guid.NewGuid().ToString("N"), Email = Guid.NewGuid().ToString("N") + "@example.invalid",
            EmailVerified = true, MfaEnabled = mfa, PasswordHash = PasswordRules.Hash(Password, mfa)
        };
        var session = new RefreshToken { UserId = user.Id, TokenHash = AuthTokenService.Hash(Guid.NewGuid().ToString()), ExpiresAt = DateTime.UtcNow.AddDays(1) };
        db.Users.Add(user);
        db.RefreshTokens.Add(session);
        if (mfa) db.MfaRecoveryCodes.Add(new MfaRecoveryCode { UserId = user.Id, CodeHash = MfaSecrets.RecoveryHash(user.Id, Recovery) });
        await db.SaveChangesAsync();
        var jwt = scope.ServiceProvider.GetRequiredService<AuthTokenService>().CreateAccessToken(user, session.Id).token;
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"access_token={jwt}; csrf_token=hardening-csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", "hardening-csrf");
        return (client, user.Id);
    }

    private static object Body(string path, string password, string? code = null) => path switch
    {
        "change-password" => new { currentPassword = password, newPassword = "a-completely-new-secret", code },
        "change-email" => new { currentPassword = password, email = Guid.NewGuid().ToString("N") + "@example.invalid", code },
        _ => new { currentPassword = password, validDays = 7, code }
    };

    private async Task<User> Stored(Guid id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    [Theory]
    [InlineData("change-password")]
    [InlineData("change-email")]
    [InlineData("finance-tokens")]
    [InlineData("passkeys/options")]
    [InlineData("calendar-feed")]
    public async Task Password_guessing_inside_a_session_activates_the_account_backoff(string path)
    {
        var (client, id) = await Account();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/" + path, Body(path, "wrong"))).StatusCode);
        Assert.True((await Stored(id)).LoginBlockedUntil > DateTime.UtcNow);
        // During the backoff not even the right password goes through.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/" + path, Body(path, Password))).StatusCode);
    }

    [Theory]
    [InlineData("change-password")]
    [InlineData("change-email")]
    [InlineData("finance-tokens")]
    [InlineData("passkeys/options")]
    [InlineData("calendar-feed")]
    public async Task Sensitive_changes_need_an_unused_mfa_code_when_mfa_is_enabled(string path)
    {
        var (client, id) = await Account(mfa: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/" + path, Body(path, Password))).StatusCode);
        var before = await Stored(id);
        Assert.Null(before.PendingEmail);
        Assert.True(PasswordRules.Verify(Password, before.PasswordHash));
        (await client.PostAsJsonAsync("/api/account/" + path, Body(path, Password, Recovery))).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull((await db.MfaRecoveryCodes.SingleAsync(c => c.UserId == id)).ConsumedAt);
        Assert.Equal(0, (await Stored(id)).LoginFailureCount);
    }

    private HttpClient Browser(string userAgent, bool https = false)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri(https ? "https://localhost" : "http://localhost") });
        client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return client;
    }
    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
    private const string Phone = "Mozilla/5.0 (iPhone; CPU iPhone OS 19_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/19.0 Mobile/15E148 Safari/604.1";
    private async Task<HttpResponseMessage> SignIn(HttpClient client, Guid id, string password = Password) =>
        await client.PostAsJsonAsync("/api/auth/login", new { username = (await Stored(id)).Username, password });
    private async Task<List<SecurityEvent>> Events(Guid id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().SecurityEvents.AsNoTracking()
            .Where(e => e.UserId == id).OrderBy(e => e.OccurredAt).ToListAsync();
    }

    [Fact]
    public async Task Https_cookies_are_host_bound_and_a_planted_unprefixed_cookie_is_ignored()
    {
        var (_, id) = await Account();
        var client = Browser(Firefox, https: true);
        var login = await SignIn(client, id);
        login.EnsureSuccessStatusCode();
        var cookies = login.Headers.GetValues("Set-Cookie").ToList();
        Assert.All(cookies, c =>
        {
            Assert.StartsWith("__Host-", c);
            Assert.Contains("; secure", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("path=/;", c + ";", StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("domain=", c, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        (await client.PostAsync("/api/auth/refresh", null)).EnsureSuccessStatusCode();

        // What a sibling subdomain could set: the same valid values without the prefix.
        var planted = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        planted.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookies.Select(c => c.Split(';')[0]["__Host-".Length..])));
        Assert.Equal(HttpStatusCode.Unauthorized, (await planted.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await planted.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Rotation_keeps_the_sign_in_time_and_cannot_pass_the_absolute_lifetime()
    {
        var (_, id) = await Account();
        var client = Browser(Phone);
        (await SignIn(client, id)).EnsureSuccessStatusCode();
        var startedAt = DateTime.UtcNow.AddDays(-89);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.RefreshTokens.SingleAsync(t => t.UserId == id && t.Device == "Safari · iPhone");
            row.StartedAt = startedAt;
            await db.SaveChangesAsync();
        }
        (await client.PostAsync("/api/auth/refresh", null)).EnsureSuccessStatusCode();
        using var check = factory.Services.CreateScope();
        var current = await check.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens
            .SingleAsync(t => t.UserId == id && t.Device == "Safari · iPhone" && t.RevokedAt == null);
        Assert.Equal(startedAt, current.StartedAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(startedAt.AddDays(90), current.ExpiresAt, TimeSpan.FromMilliseconds(1));
        var listed = (await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/account/sessions")).EnumerateArray()
            .Single(s => s.GetProperty("isCurrent").GetBoolean());
        Assert.Equal("Safari · iPhone", listed.GetProperty("device").GetString());
    }

    [Fact]
    public async Task Sign_ins_are_recorded_and_only_an_unknown_later_browser_is_new()
    {
        var (_, id) = await Account();
        var home = Browser(Firefox);
        (await SignIn(home, id)).EnsureSuccessStatusCode();
        (await SignIn(home, id)).EnsureSuccessStatusCode();
        (await SignIn(Browser(Phone), id)).EnsureSuccessStatusCode();
        await factory.EmailRequestsHandled();
        Assert.Equal([SecurityEventKind.SignIn, SecurityEventKind.SignIn, SecurityEventKind.NewBrowserSignIn], (await Events(id)).Select(e => e.Kind));

        var (other, otherId) = await Account();
        Assert.Empty((await other.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/account/security-events")).EnumerateArray());
        var own = await home.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/account/security-events");
        Assert.Equal("NewBrowserSignIn", own[0].GetProperty("kind").GetString());
        Assert.Equal("Safari · iPhone", own[0].GetProperty("device").GetString());
        Assert.NotEqual(id, otherId);
    }

    [Fact]
    public async Task Failed_sign_ins_leave_one_event_per_series()
    {
        var (_, id) = await Account();
        for (var i = 0; i < 8; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(Browser(Firefox), id, "wrong")).StatusCode);
        Assert.Equal(SecurityEventKind.SignInBlocked, Assert.Single(await Events(id)).Kind);
    }

    [Fact]
    public async Task Credential_changes_are_recorded()
    {
        var (client, id) = await Account();
        (await client.PostAsJsonAsync("/api/account/finance-tokens", Body("finance-tokens", Password))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/account/change-password", Body("change-password", Password))).EnsureSuccessStatusCode();
        Assert.Equal([SecurityEventKind.FinanceTokenCreated, SecurityEventKind.PasswordChanged], (await Events(id)).Select(e => e.Kind));
    }

    [Fact]
    public void Security_alert_names_the_event_and_is_never_sent_for_events_strangers_can_cause()
    {
        Assert.False(SecurityAlerts.IsAlert(SecurityEventKind.SignInBlocked));
        Assert.False(SecurityAlerts.IsAlert(SecurityEventKind.SignIn));
        var (subject, text) = SecurityAlerts.Compose(new(SecurityEventKind.MfaDisabled, "a@example.invalid", "ana", "Edge · Windows",
            new DateTime(2026, 12, 29, 8, 5, 0, DateTimeKind.Utc)));
        Assert.DoesNotContain("ana", subject);
        Assert.Contains("dezactivată", text);
        Assert.Contains("29.12.2026, 08:05 UTC", text);
        Assert.Contains("Edge · Windows", text);
    }

    [Theory]
    [InlineData(Firefox, "Firefox · Windows")]
    [InlineData(Phone, "Safari · iPhone")]
    [InlineData("Mozilla/5.0 (Linux; Android 16) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/144.0 Mobile Safari/537.36 EdgA/144.0", "Edge · Android")]
    [InlineData("<script>alert(1)</script>", "")]
    [InlineData(null, "")]
    public void Device_label_contains_only_known_names(string? userAgent, string expected) => Assert.Equal(expected, DeviceLabel.From(userAgent));

    [Theory]
    [InlineData("short", "ana")]
    [InlineData("Parola2026!!", "ana")]
    [InlineData("P4r0l4123456", "ana")]
    [InlineData("1234567890", "ana")]
    [InlineData("aaaaaaaaaaaa", "ana")]
    [InlineData("qwerty!@#$%^&*", "ana")]
    [InlineData("19900512 1990", "ana")]
    [InlineData("georgescu2026", "Georgescu")]
    public void Guessable_passwords_are_rejected(string password, string username) => Assert.NotNull(PasswordStrength.Problem(password, username));

    [Theory]
    [InlineData("trei cai albastri")]
    [InlineData("8#2k!9@z%4(1)")]
    [InlineData("maria merge la mare")]
    [InlineData("synthetic-password")]
    public void Reasonable_passwords_are_accepted(string password) => Assert.Null(PasswordStrength.Problem(password, "ana"));

    [Fact]
    public async Task Weak_passwords_are_refused_by_registration_and_password_change()
    {
        var register = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { username = "weak_" + Guid.NewGuid().ToString("N"), email = Guid.NewGuid().ToString("N") + "@example.invalid", password = "Parola123456" });
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
        Assert.Contains("ghicit", await register.Content.ReadAsStringAsync());
        var (client, id) = await Account();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/change-password",
            new { currentPassword = Password, newPassword = "qwerty123456" })).StatusCode);
        Assert.True(PasswordRules.Verify(Password, (await Stored(id)).PasswordHash));
    }

    [PostgresFact]
    public async Task Cleanup_removes_only_old_unconfirmed_registrations_without_data()
    {
        var old = DateTime.UtcNow.AddDays(-31);
        User New(DateTime created, bool verified = false) => new()
            { Username = "clean_" + Guid.NewGuid().ToString("N"), CreatedAt = created, EmailVerified = verified, PasswordHash = "synthetic" };
        var abandoned = New(old); var recent = New(DateTime.UtcNow.AddDays(-2)); var verified = New(old, true); var withData = New(old);
        var ids = new[] { abandoned.Id, recent.Id, verified.Id, withData.Id };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.AddRange(abandoned, recent, verified, withData);
            db.Subscriptions.Add(new SubscriptionItem { UserId = withData.Id, Name = "keep", Cost = 1 });
            db.SecurityEvents.AddRange(new SecurityEvent { UserId = verified.Id, OccurredAt = DateTime.UtcNow.AddDays(-181) },
                new SecurityEvent { UserId = verified.Id, OccurredAt = DateTime.UtcNow.AddDays(-179) });
            await db.SaveChangesAsync();
        }
        await new TokenCleanupService(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TokenCleanupService>.Instance).CleanupAsync(default);
        using var check = factory.Services.CreateScope();
        var stored = check.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(new[] { recent.Id, verified.Id, withData.Id }.Order(), (await stored.Users.Where(u => ids.Contains(u.Id)).Select(u => u.Id).ToListAsync()).Order());
        Assert.Single(await stored.SecurityEvents.Where(e => e.UserId == verified.Id).ToListAsync());
    }

    [Fact]
    public void Rate_limits_follow_the_verified_account_and_otherwise_the_address()
    {
        static HttpContext Request(string? account, bool verified)
        {
            var identity = account is null ? new ClaimsIdentity() : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, account)], verified ? "test" : null);
            return new DefaultHttpContext { User = new ClaimsPrincipal(identity), Connection = { RemoteIpAddress = IPAddress.Parse("203.0.113.7") } };
        }
        var id = Guid.NewGuid();
        Assert.Equal($"account:{id}", ClientIp.AccountPartition(Request(id.ToString(), true)));
        Assert.Null(ClientIp.AccountPartition(Request(id.ToString(), false)));
        Assert.Null(ClientIp.AccountPartition(Request("not-an-id", true)));
        Assert.Null(ClientIp.AccountPartition(Request(null, false)));
    }
}
