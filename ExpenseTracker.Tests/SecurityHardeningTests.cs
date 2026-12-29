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
}
