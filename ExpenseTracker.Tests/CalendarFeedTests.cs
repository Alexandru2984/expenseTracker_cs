using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ExpenseTracker.Tests;

[Collection("Api")]
public class CalendarFeedTests(TestApiFactory factory)
{
    private const string Secret = "calendar-account-secret";
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<(HttpClient Client, Guid Id)> Account(params SubscriptionItem[] subscriptions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Username = "cal_" + Guid.NewGuid().ToString("N"), Email = Guid.NewGuid().ToString("N") + "@example.invalid",
            EmailVerified = true, PasswordHash = PasswordRules.Hash(Secret, false)
        };
        var session = new RefreshToken { UserId = user.Id, TokenHash = AuthTokenService.Hash(Guid.NewGuid().ToString()), ExpiresAt = DateTime.UtcNow.AddDays(1) };
        foreach (var item in subscriptions) item.UserId = user.Id;
        db.Users.Add(user); db.RefreshTokens.Add(session); db.Subscriptions.AddRange(subscriptions);
        await db.SaveChangesAsync();
        var jwt = scope.ServiceProvider.GetRequiredService<AuthTokenService>().CreateAccessToken(user, session.Id).token;
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"access_token={jwt}; csrf_token=calendar-csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", "calendar-csrf");
        return (client, user.Id);
    }

    private static async Task<string> Link(HttpClient client, bool includeAmounts = false)
    {
        var response = await client.PostAsJsonAsync("/api/account/calendar-feed", new { currentPassword = Secret, includeAmounts });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;
    }
    // Long lines are folded; this puts them together again.
    private async Task<string> Read(string link)
    {
        using var phone = factory.CreateClient();
        var response = await phone.GetAsync(link);
        response.EnsureSuccessStatusCode();
        Assert.Equal("text/calendar", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadAsStringAsync()).Replace("\r\n ", "");
    }
    private static string[] Dates(string calendar, string title) => calendar.Split("BEGIN:VEVENT").Skip(1)
        .Where(e => e.Contains($"SUMMARY:{title}\r\n")).Select(e => e.Split("DTSTART;VALUE=DATE:")[1][..8]).ToArray();

    [Fact]
    public async Task The_link_shows_a_year_of_payments_without_a_session_and_without_amounts_by_default()
    {
        var first = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1);
        while (DateTime.DaysInMonth(first.Year, first.Month) < 31) first = first.AddMonths(1);
        var due = new DateOnly(first.Year, first.Month, 31);
        var (client, _) = await Account(
            new SubscriptionItem { Name = "Chirie, garaj", Cost = 321.45m, Currency = "RON", NextBillingDate = due, BillingDay = 31, TrialEndsOn = Today.AddDays(3) },
            new SubscriptionItem { Name = "Domeniu", Cost = 60, Currency = "EUR", BillingPeriod = BillingPeriod.Yearly, NextBillingDate = Today.AddDays(5) },
            new SubscriptionItem { Name = "Întârziat", Cost = 5, Currency = "RON", BillingPeriod = BillingPeriod.Yearly, NextBillingDate = Today.AddDays(-4) },
            new SubscriptionItem { Name = "Oprit", Cost = 1, Currency = "RON", NextBillingDate = Today, IsActive = false });
        var calendar = await Read(await Link(client));
        var rent = Dates(calendar, "Chirie\\, garaj");
        Assert.InRange(rent.Length, 10, 13);
        Assert.Equal(due.ToString("yyyyMMdd"), rent[0]);
        // The 31st becomes the last day of a shorter month and then goes back.
        Assert.All(rent, date => Assert.Equal(DateTime.DaysInMonth(int.Parse(date[..4]), int.Parse(date[4..6])), int.Parse(date[6..])));
        Assert.Equal(Today.AddDays(5).ToString("yyyyMMdd"), Assert.Single(Dates(calendar, "Domeniu")));
        Assert.Equal(Today.AddDays(-4).ToString("yyyyMMdd"), Dates(calendar, "Întârziat")[0]);
        Assert.Single(Dates(calendar, "Se încheie proba: Chirie\\, garaj"));
        Assert.DoesNotContain("Oprit", calendar);
        Assert.DoesNotContain("321.45", calendar);
        Assert.Contains("X-WR-CALNAME:Expense Tracker", calendar);
        var uids = calendar.Split("\r\n").Where(l => l.StartsWith("UID:")).ToArray();
        Assert.Equal(uids.Length, uids.Distinct().Count());
        Assert.Contains("321.45 RON", await Read(await Link(client, includeAmounts: true)));
    }

    [Fact]
    public async Task Goals_are_included_and_other_accounts_are_not()
    {
        var (client, id) = await Account(new SubscriptionItem { Name = "Al meu", Cost = 1, Currency = "RON", NextBillingDate = Today });
        await Account(new SubscriptionItem { Name = "Al altcuiva", Cost = 1, Currency = "RON", NextBillingDate = Today });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SavingsGoals.AddRange(new SavingsGoal { UserId = id, Name = "Vacanță", TargetAmount = 100, Currency = "RON", TargetDate = Today.AddMonths(3) },
                new SavingsGoal { UserId = id, Name = "Arhivat", TargetAmount = 100, Currency = "RON", TargetDate = Today.AddMonths(3), IsArchived = true });
            await db.SaveChangesAsync();
        }
        var calendar = await Read(await Link(client));
        Assert.Single(Dates(calendar, "Termen: Vacanță"));
        Assert.NotEmpty(Dates(calendar, "Al meu"));
        Assert.DoesNotContain("Al altcuiva", calendar);
        Assert.DoesNotContain("Arhivat", calendar);
    }

    [Fact]
    public async Task Only_the_newest_link_works_until_it_is_removed_and_the_key_is_never_stored_or_shown_again()
    {
        var (client, id) = await Account();
        using var phone = factory.CreateClient();
        var old = await Link(client);
        var link = await Link(client);
        Assert.Equal(HttpStatusCode.NotFound, (await phone.GetAsync(old)).StatusCode);
        await Read(link);
        var state = await client.GetStringAsync("/api/account/calendar-feed");
        Assert.Contains("\"active\":true", state);
        Assert.DoesNotContain("\"lastReadAt\":null", state);
        var key = link.Split("key=")[1];
        Assert.DoesNotContain(key, state);
        using (var scope = factory.Services.CreateScope())
            Assert.NotEqual(key, (await scope.ServiceProvider.GetRequiredService<AppDbContext>().CalendarFeeds.SingleAsync(f => f.UserId == id)).KeyHash);
        foreach (var wrong in new[] { "/api/calendar.ics", "/api/calendar.ics?key=", "/api/calendar.ics?key=" + new string('A', 43), link + "A", link.Replace("key=", "key=%00") })
            Assert.Equal(HttpStatusCode.NotFound, (await phone.GetAsync(wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/account/calendar-feed")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await phone.GetAsync(link)).StatusCode);
        Assert.Contains("\"active\":false", await client.GetStringAsync("/api/account/calendar-feed"));
    }
}
