using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ExpenseTracker.Tests;

/// <summary>Nobody learns from the site whether an email address has an account, except its owner by email.</summary>
[Collection("Api")]
public class AccountEnumerationTests(TestApiFactory factory)
{
    private const string Password = "enumeration-test-password";
    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..12];
    private static string NewEmail() => Guid.NewGuid().ToString("N") + "@example.invalid";

    private async Task<User> Account()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Username = Unique("known_"), Email = NewEmail(), EmailVerified = true, PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password) };
        db.Users.Add(user); await db.SaveChangesAsync();
        return user;
    }

    private async Task<T> Read<T>(Func<AppDbContext, Task<T>> query)
    {
        await factory.EmailRequestsHandled();
        using var scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<string> Body(HttpResponseMessage response, params string[] own)
    {
        var body = await response.Content.ReadAsStringAsync();
        return own.Aggregate(body, (text, value) => text.Replace(value, "*"));
    }

    [Fact]
    public async Task Registration_and_everything_after_it_look_the_same_for_a_known_address()
    {
        var known = await Account(); using var client = factory.CreateClient();
        async Task<List<(HttpStatusCode, string)>> Walk(string email)
        {
            var username = Unique("walker_"); var results = new List<(HttpStatusCode, string)>();
            foreach (var (path, body) in new (string, object)[]
            {
                ("register", new { username, email, password = Password }),
                ("login", new { username, password = Password }),
                ("login", new { username, password = Password + "x" }),
                ("resend-code", new { username }),
                ("verify-email", new { username, code = "00000-AAAAA" }),
                ("register", new { username, email, password = Password }),
            })
            {
                var response = await client.PostAsJsonAsync("/api/auth/" + path, body);
                results.Add((response.StatusCode, await Body(response, username, email)));
            }
            return results;
        }

        var fresh = await Walk(NewEmail()); var taken = await Walk(known.Email!);
        Assert.Equal(HttpStatusCode.OK, fresh[0].Item1);
        static string WithoutTrace(string body) => System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", "");
        Assert.Equal(fresh.Select(r => (r.Item1, WithoutTrace(r.Item2))), taken.Select(r => (r.Item1, WithoutTrace(r.Item2))));
    }

    [Fact]
    public async Task Registering_a_known_address_changes_nothing_for_its_owner_except_one_notice()
    {
        var known = await Account(); using var client = factory.CreateClient();
        var names = new[] { Unique("squatter_"), Unique("squatter_"), Unique("squatter_") };
        foreach (var username in names)
            (await client.PostAsJsonAsync("/api/auth/register", new { username, email = known.Email!.ToUpperInvariant(), password = Password + "x" })).EnsureSuccessStatusCode();

        Assert.Equal(0, await Read(db => db.Users.CountAsync(u => names.Contains(u.Username) && (u.Email != null || u.EmailVerified))));
        Assert.Equal(1, await Read(db => db.Users.CountAsync(u => u.Email == known.Email && u.PasswordHash == known.PasswordHash && u.EmailVerified)));
        Assert.Equal(new[] { VerificationPurpose.RegistrationNotice },
            await Read(db => db.VerificationCodes.Where(c => c.UserId == known.Id).Select(c => c.Purpose).ToArrayAsync()));
        (await client.PostAsJsonAsync("/api/auth/login", new { known.Username, password = Password })).EnsureSuccessStatusCode();
    }

    [PostgresFact]
    public async Task Simultaneous_registrations_with_one_address_both_get_the_usual_answer()
    {
        var email = NewEmail(); var names = Enumerable.Range(0, 4).Select(_ => Unique("race_")).ToArray();
        using var client = factory.CreateClient();
        var responses = await Task.WhenAll(names.Select(username => client.PostAsJsonAsync("/api/auth/register", new { username, email, password = Password })));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await Read(db => db.Users.CountAsync(u => u.Email == email)));
        Assert.Equal(4, await Read(db => db.Users.CountAsync(u => names.Contains(u.Username))));
    }

    [Fact]
    public async Task A_signed_in_user_cannot_test_addresses_either()
    {
        var known = await Account(); var statuses = new List<string>();
        foreach (var target in new[] { NewEmail(), known.Email! })
        {
            var user = await Account(); using var client = factory.CreateClient();
            var login = await client.PostAsJsonAsync("/api/auth/login", new { user.Username, password = Password });
            var csrf = login.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]).Single(c => c.StartsWith("csrf_token="))["csrf_token=".Length..];
            client.DefaultRequestHeaders.Add("X-CSRF-Token", Uri.UnescapeDataString(csrf));
            var change = await client.PostAsJsonAsync("/api/account/change-email", new { email = target, currentPassword = Password });
            var confirm = await client.PostAsJsonAsync("/api/account/confirm-email-change", new { code = "00000-AAAAA" });
            var fields = string.Join(",", (await change.Content.ReadFromJsonAsync<JsonElement>()).EnumerateObject().Select(p => p.Name));
            statuses.Add($"{change.StatusCode} {fields} {confirm.StatusCode}");
        }
        Assert.Equal(statuses[0], statuses[1]);
        Assert.StartsWith("OK", statuses[0]);
    }

    [PostgresFact]
    public async Task One_reset_code_works_once_even_for_simultaneous_requests()
    {
        var user = await Account();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.VerificationCodes.Add(new VerificationCode { UserId = user.Id, Purpose = VerificationPurpose.PasswordReset,
                CodeHash = scope.ServiceProvider.GetRequiredService<AuthTokenService>().HashVerificationCode(user, VerificationPurpose.PasswordReset, "ABCDE12345"),
                ExpiresAt = DateTime.UtcNow.AddMinutes(10) }); await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            client.PostAsJsonAsync("/api/auth/reset-password", new { user.Email, code = "ABCDE-12345", newPassword = Password + i })));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Conflict }));
    }

    [PostgresFact]
    public async Task Cleanup_keeps_the_codes_that_bound_the_emails_of_an_account()
    {
        var user = await Account(); var now = DateTime.UtcNow;
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var hours in new[] { 2, 3, 4, 5, 24 * 8 })
            db.VerificationCodes.Add(new VerificationCode { UserId = user.Id, Purpose = VerificationPurpose.PasswordReset, CodeHash = "synthetic",
                CreatedAt = now.AddHours(-hours), ExpiresAt = now.AddHours(-hours + 1) });
        await db.SaveChangesAsync();
        var cleanup = new TokenCleanupService(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TokenCleanupService>.Instance);
        await cleanup.CleanupAsync(CancellationToken.None);
        Assert.Equal(4, await db.VerificationCodes.CountAsync(c => c.UserId == user.Id));
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("::ffff:203.0.113.5", "203.0.113.5", true)]
    [InlineData("203.0.113.5", "203.0.113.6", false)]
    public void Rate_limits_count_an_IPv6_network_as_one_client(string first, string second, bool same)
    {
        static string Partition(string address)
        {
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);
            return ExpenseTracker.Api.Infrastructure.ClientIp.Partition(context);
        }
        Assert.Equal(same, Partition(first) == Partition(second));
    }
}
