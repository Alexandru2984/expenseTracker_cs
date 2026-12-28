using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Xunit;

namespace ExpenseTracker.Tests;

public class VerificationServiceTests
{
    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    { ["Jwt:Secret"] = "verification-test-secret-at-least-32-chars" }).Build();

    private static VerificationService Svc(AppDbContext db)
    {
        var email = new EmailService(new ConfigurationBuilder().Build(),
            NullLogger<EmailService>.Instance);
        return new VerificationService(db, email, new AuthTokenService(Configuration()));
    }

    private static async Task<User> SeedUser(AppDbContext db)
    {
        var user = new User { Id = Guid.NewGuid(), Username = "u", Email = "u@example.com" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    // Inserts a code row directly with a known plaintext so we can exercise Consume.
    private static async Task SeedCode(AppDbContext db, Guid userId, string plaintext,
        VerificationPurpose purpose = VerificationPurpose.EmailVerification, int ttlMinutes = 15)
    {
        db.VerificationCodes.Add(new VerificationCode
        {
            UserId = userId,
            Purpose = purpose,
            CodeHash = new AuthTokenService(Configuration()).HashVerificationCode((await db.Users.FindAsync(userId))!, purpose, plaintext),
            ExpiresAt = DateTime.UtcNow.AddMinutes(ttlMinutes)
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Consume_accepts_the_correct_code_once()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12345");

        Assert.True(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "ABCDE12345"));
        // Second attempt fails: the code was consumed (single use).
        Assert.False(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "ABCDE12345"));
    }

    [Fact]
    public async Task Consume_rejects_a_wrong_code()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12345");

        Assert.False(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "00000AAAAA"));
    }

    [Fact]
    public async Task Consume_rejects_an_expired_code()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12345", ttlMinutes: -1);

        Assert.False(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "ABCDE12345"));
    }

    [Fact]
    public async Task Wrong_codes_never_cancel_the_code_in_the_inbox()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12345");

        // Anybody can send these; only the rate limits per client apply to them.
        for (var i = 0; i < 50; i++)
            Assert.False(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, $"{i:D10}"));

        Assert.True(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "ABCDE12345"));
    }

    [Theory]
    [InlineData("ABCDE-12045")]
    [InlineData(" abcde 12045 ")]
    [InlineData("abcde-i2o45")]
    public async Task Codes_are_accepted_the_way_people_type_them(string typed)
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12045");
        Assert.True(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, typed));
    }

    [Fact]
    public async Task Requesting_another_code_keeps_the_earlier_one_and_using_one_ends_both()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        await SeedCode(db, user.Id, "ABCDE12345");
        (await db.VerificationCodes.SingleAsync()).CreatedAt = DateTime.UtcNow.AddMinutes(-2);
        await db.SaveChangesAsync();
        Assert.True((await Svc(db).IssueAsync(user, VerificationPurpose.EmailVerification)).Sent);

        Assert.True(await Svc(db).ConsumeAsync(user, VerificationPurpose.EmailVerification, "ABCDE12345"));
        Assert.Equal(0, await db.VerificationCodes.CountAsync(c => c.ConsumedAt == null));
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(3, 60)]
    [InlineData(4, 300)]
    [InlineData(5, 900)]
    [InlineData(6, 1800)]
    [InlineData(40, 1800)]
    public async Task The_wait_grows_with_the_emails_of_the_day_and_new_codes_do_not_reset_it(int sent, int seconds)
    {
        var db = NewDb();
        var user = await SeedUser(db);
        var other = new User { Username = "other", Email = "other@example.com" };
        db.Users.Add(other);
        var last = DateTime.UtcNow;
        for (var i = 0; i < sent; i++)
            db.VerificationCodes.Add(new VerificationCode { UserId = user.Id, Purpose = VerificationPurpose.PasswordReset,
                CodeHash = "synthetic", CreatedAt = last.AddMinutes(-30 * i), ExpiresAt = last });
        user.VerificationEmailSentAt = last;
        await db.SaveChangesAsync();

        // Both anonymous purposes share the budget, and the wait stays below the lifetime of a code.
        foreach (var purpose in new[] { VerificationPurpose.PasswordReset, VerificationPurpose.EmailVerification })
        {
            Assert.InRange(await Svc(db).RetryAfterAsync(user, purpose, last.AddSeconds(seconds - 5)), 1, 5);
            Assert.Equal(0, await Svc(db).RetryAfterAsync(user, purpose, last.AddSeconds(seconds)));
        }
        Assert.True(seconds < VerificationService.TtlMinutes * 60);
        Assert.Equal(0, await Svc(db).RetryAfterAsync(other, VerificationPurpose.PasswordReset, last));
        // Strangers cannot use up the emails of the signed-in owner.
        Assert.Equal(0, await Svc(db).RetryAfterAsync(user, VerificationPurpose.EmailChange, last.AddSeconds(60)));
    }

    [Fact]
    public async Task The_budget_recovers_after_a_day()
    {
        var db = NewDb();
        var user = await SeedUser(db);
        var last = DateTime.UtcNow.AddHours(-24);
        for (var i = 0; i < 20; i++)
            db.VerificationCodes.Add(new VerificationCode { UserId = user.Id, Purpose = VerificationPurpose.PasswordReset,
                CodeHash = "synthetic", CreatedAt = last.AddMinutes(-i), ExpiresAt = last });
        user.VerificationEmailSentAt = last;
        await db.SaveChangesAsync();
        Assert.True((await Svc(db).IssueAsync(user, VerificationPurpose.PasswordReset)).Sent);
        Assert.InRange(await Svc(db).RetryAfterAsync(user, VerificationPurpose.PasswordReset, DateTime.UtcNow), 1, 60);
    }

    [Fact]
    public async Task Cooldown_does_not_invalidate_the_existing_code_and_is_shared_by_all_purposes()
    {
        using var db = NewDb();
        var user = await SeedUser(db);
        Assert.True((await Svc(db).IssueAsync(user, VerificationPurpose.EmailVerification)).Sent);
        var hash = (await db.VerificationCodes.SingleAsync()).CodeHash;
        db.ChangeTracker.Clear();
        user = (await db.Users.FindAsync(user.Id))!;
        var retry = await Svc(db).IssueAsync(user, VerificationPurpose.PasswordReset);
        Assert.False(retry.Sent);
        Assert.InRange(retry.RetryAfterSeconds, 1, 60);
        var saved = await db.VerificationCodes.SingleAsync();
        Assert.Equal(hash, saved.CodeHash);
        Assert.Null(saved.ConsumedAt);
    }
}

[Collection("Api")]
public class CsrfEnforcementTests
{
    private readonly TestApiFactory _factory;
    public CsrfEnforcementTests(TestApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Request_bootstraps_a_readable_csrf_cookie()
    {
        var client = _factory.CreateClient();
        // An anonymous request that reaches the CSRF middleware (here an unmatched
        // route, which passes authorization) gets a token issued, so the SPA
        // always has a value to echo back on later unsafe calls.
        var res = await client.GetAsync("/csrf-probe");

        var setCookies = res.Headers.TryGetValues("Set-Cookie", out var values)
            ? string.Join("; ", values) : "";
        Assert.Contains("csrf_token=", setCookies);
    }

    [Fact]
    public async Task Refresh_without_cookie_is_unauthorized()
    {
        var client = _factory.CreateClient();
        // Auth endpoints are CSRF-exempt, so this reaches the handler and 401s.
        var res = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
