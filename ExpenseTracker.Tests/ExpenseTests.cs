using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExpenseTracker.Tests;

[Collection("Api")]
public class ExpenseTests(TestApiFactory factory)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static string Month(DateOnly date) => date.ToString("yyyy-MM");

    private static object Entry(Guid? id = null, decimal amount = 12.5m, string kind = "Expense", string title = "Cafea",
        string category = "Mâncare", string currency = "RON", DateOnly? on = null, Guid? version = null, string note = "") =>
        new { id = id ?? Guid.NewGuid(), kind, title, amount, currency, category, occurredOn = on ?? Today, note, version };

    private static async Task<JsonElement> Add(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/transactions", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task Db(Func<AppDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<SubscriptionItem> Subscription(Guid owner, DateOnly due, Action<SubscriptionItem>? change = null)
    {
        var item = new SubscriptionItem { UserId = owner, Name = "Netflix", Cost = 40, Currency = "RON", Category = "Streaming", NextBillingDate = due };
        change?.Invoke(item);
        await Db(async db => { db.Subscriptions.Add(item); await db.SaveChangesAsync(); });
        return item;
    }

    [Fact]
    public async Task Entries_are_private_to_their_account_even_with_the_same_id()
    {
        var (owner, _) = await TestAccount.Create(factory); var (other, _) = await TestAccount.Create(factory);
        var id = Guid.NewGuid();
        var saved = await Add(owner, Entry(id));
        var version = saved.GetProperty("version").GetGuid();
        Assert.Equal(0, (await other.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/transactions/{id}", Entry(version: version))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/transactions/{id}?version={version}")).StatusCode);
        // An id that another account already uses neither fails nor reveals anything.
        await Add(other, Entry(id, 99));
        Assert.Equal(12.5m, (await owner.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("items")[0].GetProperty("amount").GetDecimal());
        Assert.DoesNotContain("userId", saved.ToString());
    }

    [Fact]
    public async Task A_repeated_create_is_saved_once_and_different_content_is_refused()
    {
        var (client, _) = await TestAccount.Create(factory); var id = Guid.NewGuid();
        await Add(client, Entry(id));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/transactions", Entry(id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/transactions", Entry(id, 13))).StatusCode);
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Stale_edits_are_refused_and_a_deleted_entry_can_be_restored()
    {
        var (client, _) = await TestAccount.Create(factory); var id = Guid.NewGuid();
        var version = (await Add(client, Entry(id))).GetProperty("version").GetGuid();
        var updated = await client.PutAsJsonAsync($"/api/transactions/{id}", Entry(amount: 20, title: "Prânz", version: version));
        updated.EnsureSuccessStatusCode();
        var fresh = (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetGuid();
        Assert.NotEqual(version, fresh);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/transactions/{id}", Entry(version: version))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/transactions/{id}?version={version}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/transactions/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/transactions/{id}?version={fresh}")).StatusCode);
        await Add(client, Entry(id, 20, title: "Prânz"));
    }

    [Theory]
    [InlineData(0)] [InlineData(-5)] [InlineData(1.234)] [InlineData(1000001)]
    public async Task Invalid_amounts_are_refused(decimal amount)
    {
        var (client, _) = await TestAccount.Create(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/transactions", Entry(amount: amount))).StatusCode);
    }

    [Fact]
    public async Task Invalid_dates_text_and_filters_are_refused()
    {
        var (client, _) = await TestAccount.Create(factory);
        foreach (var body in new[] { Entry(on: Today.AddDays(2)), Entry(on: new DateOnly(1999, 12, 31)), Entry(title: "  "), Entry(title: "a\u0001b"),
            Entry(currency: "R1N"), Entry(kind: "Gift"), Entry(Guid.Empty), Entry(category: new string('x', 101)), Entry(note: new string('x', 501)) })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/transactions", body)).StatusCode);
        foreach (var query in new[] { "month=2026-13", "month=2026", "kind=Gift", "take=101", "skip=-1", "currency=R1N" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/transactions?" + query)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/transactions")).StatusCode);
    }

    [Fact]
    public async Task Listing_filters_and_totals_cover_every_page_and_keep_currencies_apart()
    {
        var (client, _) = await TestAccount.Create(factory);
        var lastMonth = new DateOnly(Today.Year, Today.Month, 1).AddDays(-1);
        await Add(client, Entry(amount: 10)); await Add(client, Entry(amount: 15, category: "mâncare ")); await Add(client, Entry(amount: 7, currency: "EUR", category: ""));
        await Add(client, Entry(amount: 5000, kind: "Income", title: "Salariu", category: "Salariu")); await Add(client, Entry(amount: 99, on: lastMonth));
        async Task<JsonElement> Get(string query) => await client.GetFromJsonAsync<JsonElement>("/api/transactions?" + query);
        var page = await Get($"month={Month(Today)}&take=1");
        Assert.Single(page.GetProperty("items").EnumerateArray()); Assert.Equal(4, page.GetProperty("total").GetInt32());
        var totals = page.GetProperty("totals").EnumerateArray().ToDictionary(t => t.GetProperty("currency").GetString() + t.GetProperty("kind").GetString(), t => t.GetProperty("amount").GetDecimal());
        Assert.Equal(new Dictionary<string, decimal> { ["RONExpense"] = 25, ["RONIncome"] = 5000, ["EURExpense"] = 7 }, totals);
        Assert.Equal(3, (await Get("category=MÂNCARE")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Get("category=Altele")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Get("kind=Income&search=salar")).GetProperty("total").GetInt32());
        var categories = await client.GetFromJsonAsync<JsonElement>("/api/transactions/categories");
        Assert.Equal(3, categories[0].GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Import_skips_what_is_already_there_but_keeps_equal_payments_of_the_same_file()
    {
        var (client, _) = await TestAccount.Create(factory);
        var body = new { items = new[] { Entry(title: "Metrou", amount: 5), Entry(title: "Metrou", amount: 5), Entry(title: "Chirie", amount: 2000) } };
        async Task<(int, int)> Import(object items)
        {
            var response = await client.PostAsJsonAsync("/api/transactions/import", items); response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            return (json.GetProperty("imported").GetInt32(), json.GetProperty("skipped").GetInt32());
        }
        Assert.Equal((3, 0), await Import(body));
        Assert.Equal((0, 3), await Import(body));
        Assert.Equal((1, 2), await Import(new { items = new[] { Entry(title: "metrou", amount: 5), Entry(title: "Metrou", amount: 5), Entry(title: "Metrou", amount: 5) } }));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/transactions/import", new { items = new[] { Entry(), Entry(amount: -1) } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/transactions/import", new { items = Array.Empty<object>() })).StatusCode);
        Assert.Equal(4, (await client.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Export_neutralises_spreadsheet_formulas_and_contains_only_owned_rows()
    {
        var (client, _) = await TestAccount.Create(factory); var (other, _) = await TestAccount.Create(factory);
        await Add(client, Entry(title: "=HYPERLINK(\"x\")", note: "a,b")); await Add(other, Entry(title: "străin"));
        var csv = await client.GetStringAsync("/api/transactions/export");
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\",12.50,RON", csv);
        Assert.DoesNotContain("străin", csv);
    }

    [Fact]
    public async Task Report_groups_by_category_and_compares_with_the_previous_month()
    {
        var (client, _) = await TestAccount.Create(factory); var (other, _) = await TestAccount.Create(factory);
        await Add(other, Entry(amount: 777));
        // A finished month is compared with the whole month before it.
        var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1); var before = month.AddMonths(-1);
        await Add(client, Entry(amount: 30, on: month)); await Add(client, Entry(amount: 20, on: month.AddDays(5), category: "MÂNCARE"));
        await Add(client, Entry(amount: 100, on: month.AddDays(5), title: "Bilet", category: "Transport"));
        await Add(client, Entry(amount: 900, on: month, kind: "Income", title: "Salariu"));
        await Add(client, Entry(amount: 25, on: before)); await Add(client, Entry(amount: 60, on: before.AddDays(27), category: "Sport"));
        var report = await client.GetFromJsonAsync<JsonElement>($"/api/reports/month?month={Month(month)}");
        Assert.False(report.GetProperty("isPartial").GetBoolean());
        var ron = Assert.Single(report.GetProperty("currencies").EnumerateArray());
        decimal D(string name) => ron.GetProperty(name).GetDecimal();
        Assert.Equal((150m, 900m, 85m, 0m), (D("expense"), D("income"), D("previousExpense"), D("previousIncome")));
        var categories = ron.GetProperty("byCategory").EnumerateArray().Select(c => (c.GetProperty("category").GetString(), c.GetProperty("amount").GetDecimal(), c.GetProperty("previousAmount").GetDecimal())).ToList();
        Assert.Equal([("Transport", 100m, 0m), ("MÂNCARE", 50m, 25m), ("Sport", 0m, 60m)], categories);
        Assert.Equal(2, ron.GetProperty("byDay").GetArrayLength()); Assert.Equal("Bilet", ron.GetProperty("top")[0].GetProperty("title").GetString());
        var trend = ron.GetProperty("trend").EnumerateArray().ToList();
        Assert.Equal(12, trend.Count); Assert.Equal(150m, trend[^1].GetProperty("expense").GetDecimal()); Assert.Equal(85m, trend[^2].GetProperty("expense").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/month?month=1900-01")).StatusCode);
    }

    [Fact]
    public async Task A_running_month_is_compared_with_the_same_days_of_the_previous_one()
    {
        var (client, userId) = await TestAccount.Create(factory);
        await Db(async db =>
        {
            foreach (var (day, amount) in new[] { (new DateOnly(2026, 2, 28), 10m), (new DateOnly(2026, 3, 30), 5m), (new DateOnly(2026, 2, 10), 3m) })
                db.Ledger.Add(new LedgerEntry { Id = Guid.NewGuid(), UserId = userId, Title = "x", Amount = amount, CategoryKey = "ALTELE", OccurredOn = day });
            await db.SaveChangesAsync();
            async Task<decimal> Previous(int day) => (await LedgerReport.BuildAsync(db, userId, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, day), default)).Currencies.Single().PreviousExpense;
            Assert.Equal(3m, await Previous(27)); Assert.Equal(13m, await Previous(28)); Assert.Equal(13m, await Previous(30)); Assert.Equal(13m, await Previous(31));
        });
    }

    [Fact]
    public async Task Budgets_show_recorded_spending_and_what_is_still_due_this_month()
    {
        var (client, owner) = await TestAccount.Create(factory);
        (await client.PostAsJsonAsync("/api/budgets", new { currency = "RON", category = "streaming", monthlyLimit = 100 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/budgets", new { currency = "RON", category = "", monthlyLimit = 500 })).EnsureSuccessStatusCode();
        await Subscription(owner, Today);
        await Add(client, Entry(amount: 30, category: "Streaming")); await Add(client, Entry(amount: 11, category: "Altceva"));
        await Add(client, Entry(amount: 500, kind: "Income", category: "Streaming")); await Add(client, Entry(amount: 9, currency: "EUR", category: "Streaming"));
        var budgets = (await client.GetFromJsonAsync<JsonElement>("/api/budgets")).EnumerateArray().ToDictionary(b => b.GetProperty("category").GetString()!);
        Assert.Equal((30m, 40m), (budgets["streaming"].GetProperty("spentThisMonth").GetDecimal(), budgets["streaming"].GetProperty("dueThisMonth").GetDecimal()));
        Assert.Equal((41m, 40m), (budgets[""].GetProperty("spentThisMonth").GetDecimal(), budgets[""].GetProperty("dueThisMonth").GetDecimal()));
        Assert.Equal(40m, budgets["streaming"].GetProperty("monthlyPlanned").GetDecimal());
    }

    [Fact]
    public async Task Names_and_categories_are_listed_alphabetically_in_Romanian()
    {
        var (client, owner) = await TestAccount.Create(factory);
        string[] sorted = ["altele", "Bancă", "iCloud", "Internet", "Întreținere", "Sala", "Școală", "Transport", "Țuică", "Ziare"];
        foreach (var name in sorted.Reverse())
        {
            await Subscription(owner, Today.AddDays(3), s => { s.Name = name; s.Category = name; });
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/budgets", new { currency = "RON", category = name, monthlyLimit = 10 })).StatusCode);
        }
        async Task<string?[]> Listed(string url, string field)
        {
            var json = await client.GetFromJsonAsync<JsonElement>(url);
            return (json.ValueKind == JsonValueKind.Array ? json : json.GetProperty("items")).EnumerateArray().Select(x => x.GetProperty(field).GetString()).ToArray();
        }
        Assert.Equal(sorted, await Listed("/api/subscriptions", "name"));
        Assert.Equal(sorted, await Listed("/api/subscriptions?sortBy=category", "category"));
        Assert.Equal(sorted.Reverse(), await Listed("/api/subscriptions?sortDesc=true", "name"));
        Assert.Equal(sorted, await Listed("/api/budgets", "category"));
    }

    [Fact]
    public async Task Paying_records_the_expense_once_and_moves_the_due_date()
    {
        var (client, owner) = await TestAccount.Create(factory); var (other, _) = await TestAccount.Create(factory);
        var item = await Subscription(owner, Today); var id = Guid.NewGuid();
        object Pay(Guid key, decimal amount = 42) => new { id = key, expectedNextBillingDate = Today, paidOn = Today, amount };
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/subscriptions/{item.Id}/payments", Pay(id))).StatusCode);
        var paid = await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/payments", Pay(id)); paid.EnsureSuccessStatusCode();
        var next = Today.AddMonths(1).ToString("yyyy-MM-dd");
        Assert.Equal(next, (await paid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nextBillingDate").GetString());
        var retry = await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/payments", Pay(id)); retry.EnsureSuccessStatusCode();
        Assert.Equal(next, (await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nextBillingDate").GetString());
        // Another tab still shows the old date.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/payments", Pay(Guid.NewGuid()))).StatusCode);
        var entry = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("items").EnumerateArray());
        Assert.Equal(("Netflix", 42m, "Streaming", item.Id), (entry.GetProperty("title").GetString(), entry.GetProperty("amount").GetDecimal(), entry.GetProperty("category").GetString(), entry.GetProperty("subscriptionId").GetGuid()));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/subscriptions/{item.Id}")).StatusCode);
        entry = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("subscriptionId").ValueKind);
    }

    [Fact]
    public async Task Skipping_moves_an_old_due_date_past_today_without_an_expense()
    {
        var (client, owner) = await TestAccount.Create(factory); var old = Today.AddMonths(-3).AddDays(-1);
        var item = await Subscription(owner, old);
        var response = await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/skip", new { expectedNextBillingDate = old }); response.EnsureSuccessStatusCode();
        var next = DateOnly.Parse((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nextBillingDate").GetString()!);
        Assert.True(next >= Today && next < Today.AddDays(32));
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>("/api/transactions")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/skip", new { expectedNextBillingDate = old })).StatusCode);
    }

    [Fact]
    public void Moving_the_due_date_keeps_the_original_day_of_the_month()
    {
        var item = new SubscriptionItem { NextBillingDate = new(2027, 1, 31) };
        var dates = new List<DateOnly>();
        for (var i = 0; i < 3; i++) { SubscriptionSchedule.Advance(item); dates.Add(item.NextBillingDate); }
        Assert.Equal([new(2027, 2, 28), new(2027, 3, 31), new(2027, 4, 30)], dates);
        Assert.Equal([new(2027, 4, 30), new(2027, 5, 31)], SubscriptionInsights.Occurrences(item, new(2027, 4, 1), new(2027, 6, 1)));
        var leap = new SubscriptionItem { NextBillingDate = new(2028, 2, 29), BillingPeriod = BillingPeriod.Yearly };
        for (var i = 0; i < 4; i++) SubscriptionSchedule.Advance(leap);
        Assert.Equal(new DateOnly(2032, 2, 29), leap.NextBillingDate);
    }

    [Fact]
    public async Task Automatic_recording_catches_up_once_and_ignores_paused_and_manual_subscriptions()
    {
        var (_, owner) = await TestAccount.Create(factory);
        var now = new DateTime(2027, 3, 31, 6, 0, 0, DateTimeKind.Utc);
        var item = await Subscription(owner, new(2027, 1, 31), s => s.AutoRecord = true);
        await Subscription(owner, new(2027, 1, 31)); await Subscription(owner, new(2027, 1, 31), s => { s.AutoRecord = true; s.IsActive = false; });
        var free = await Subscription(owner, new(2027, 3, 1), s => { s.AutoRecord = true; s.Cost = 0; });
        for (var run = 0; run < 2; run++)
            await Db(async db => await new SubscriptionPayments(db, new ReminderClock(now), NullLogger<SubscriptionPayments>.Instance).RecordDueAsync(default));
        await Db(async db =>
        {
            var entries = await db.Ledger.Where(e => e.UserId == owner).OrderBy(e => e.OccurredOn).ToListAsync();
            Assert.Equal([new(2027, 1, 31), new(2027, 2, 28), new(2027, 3, 31)], entries.Select(e => e.OccurredOn));
            Assert.All(entries, e => Assert.Equal((item.Id, 40m, "STREAMING"), (e.SubscriptionId!.Value, e.Amount, e.CategoryKey)));
            Assert.Equal(new DateOnly(2027, 4, 30), (await db.Subscriptions.SingleAsync(s => s.Id == item.Id)).NextBillingDate);
            Assert.Equal(new DateOnly(2027, 4, 1), (await db.Subscriptions.SingleAsync(s => s.Id == free.Id)).NextBillingDate);
            await db.Subscriptions.Where(s => s.UserId == owner).ForEachAsync(s => db.Remove(s)); await db.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task Automatic_recording_never_backfills_when_it_is_turned_on_or_resumed()
    {
        var (client, owner) = await TestAccount.Create(factory); var old = Today.AddMonths(-4);
        object Body(DateOnly due, bool? autoRecord) => new { name = "Netflix", cost = 40, currency = "RON", billingPeriod = "Monthly", nextBillingDate = due, category = "", isActive = true, autoRecord };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/subscriptions", Body(old, true))).StatusCode);
        var item = await Subscription(owner, old);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/subscriptions/{item.Id}", Body(old, true))).StatusCode);
        var enabled = await client.PutAsJsonAsync($"/api/subscriptions/{item.Id}", Body(Today, true)); enabled.EnsureSuccessStatusCode();
        Assert.True((await enabled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("autoRecord").GetBoolean());
        // A client that does not know the field must not switch it off.
        var kept = await client.PutAsJsonAsync($"/api/subscriptions/{item.Id}", new { name = "Netflix", cost = 40, currency = "RON", billingPeriod = "Monthly", nextBillingDate = Today });
        Assert.True((await kept.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("autoRecord").GetBoolean());
        await Db(async db => { var s = await db.Subscriptions.SingleAsync(s => s.Id == item.Id); s.IsActive = false; s.NextBillingDate = old; await db.SaveChangesAsync(); });
        var resumed = await client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/status", new { isActive = true }); resumed.EnsureSuccessStatusCode();
        Assert.True(DateOnly.Parse((await resumed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nextBillingDate").GetString()!) >= Today);
    }

    [Fact]
    public async Task Calendar_combines_recorded_expected_trial_and_goal_days_of_one_account()
    {
        var (client, owner) = await TestAccount.Create(factory); var (other, otherId) = await TestAccount.Create(factory);
        var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(2);
        await Subscription(owner, Today); await Subscription(otherId, Today, s => s.Name = "străin");
        await Subscription(owner, month.AddDays(9), s => { s.Name = "Probă"; s.TrialEndsOn = month.AddDays(8); });
        (await client.PostAsJsonAsync("/api/goals", new { name = "Vacanță", description = "", currency = "RON", targetAmount = 100, monthlyContribution = 0, targetDate = month.AddDays(3), isArchived = false })).EnsureSuccessStatusCode();
        await Add(client, Entry());
        var future = await client.GetFromJsonAsync<JsonElement>($"/api/reports/calendar?month={Month(month)}");
        Assert.Equal(["due", "due", "goal", "trial"], future.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("type").GetString()!).Order(StringComparer.Ordinal));
        var current = (await client.GetFromJsonAsync<JsonElement>("/api/reports/calendar")).GetProperty("events").EnumerateArray().ToList();
        Assert.Contains(current, e => e.GetProperty("type").GetString() == "expense" && e.GetProperty("date").GetString() == Today.ToString("yyyy-MM-dd"));
        Assert.DoesNotContain(current.Concat(future.GetProperty("events").EnumerateArray()), e => e.GetProperty("title").GetString() == "străin");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/reports/calendar?month=nope")).StatusCode);
    }

    [PostgresFact]
    public async Task Concurrent_payments_of_one_due_date_record_a_single_expense()
    {
        var (client, owner) = await TestAccount.Create(factory); var item = await Subscription(owner, Today);
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsJsonAsync($"/api/subscriptions/{item.Id}/payments",
            new { id = Guid.NewGuid(), expectedNextBillingDate = Today, paidOn = Today, amount = 40 })));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        await Db(async db => Assert.Equal(1, await db.Ledger.CountAsync(e => e.UserId == owner)));
    }
}
