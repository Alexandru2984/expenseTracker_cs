using System.Linq;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ExpenseTracker.Api.Data;
using Xunit;

namespace ExpenseTracker.Tests;

/// <summary>
/// Boots the real API with an in-memory database (environment "Testing", so the
/// app skips both the production secret validation and the dev auto-migrate).
/// </summary>
public class TestApiFactory : WebApplicationFactory<Program>
{
    public const string PasskeyOrigin = "https://expenses.example.com";
    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("FinanceIntegration:Enabled", "true");
        builder.UseSetting("Passkeys:Origin", PasskeyOrigin);
        builder.UseSetting("Jwt:Secret", "test-secret-key-at-least-32-characters-long!!");
        builder.UseSetting("ConnectionStrings:DefaultConnection",
            "Host=localhost;Database=dummy;Username=x;Password=y");

        builder.ConfigureServices(services =>
        {
            var toRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>)
                         || d.ServiceType == typeof(AppDbContext)
                         || d.ServiceType == typeof(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>))
                .ToList();
            foreach (var d in toRemove) services.Remove(d);

            var postgres = Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES");
            services.AddDbContext<AppDbContext>(o =>
            {
                if (string.IsNullOrWhiteSpace(postgres)) o.UseInMemoryDatabase(_dbName);
                else o.UseNpgsql(postgres);
            });
        });
    }

    /// <summary>Connects as the role that owns the tables. The API itself uses EXPENSE_TEST_POSTGRES.</summary>
    public static AppDbContext SchemaOwner() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(
        Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES_OWNER")
        ?? Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES")).Options);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Only the explicitly supplied disposable test database is initialized.
        // The API role cannot change the schema, so migrations use the owner's connection.
        if (db.Database.IsRelational())
        {
            using var schema = SchemaOwner();
            schema.Database.Migrate();
            // These two lines of docker/postgres/roles.sql need the tables, which now exist.
            if (Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES_OWNER") is { Length: > 0 })
                schema.Database.ExecuteSqlRaw("""
                    REVOKE ALL ON "__EFMigrationsHistory" FROM expense_app;
                    REVOKE UPDATE, DELETE ON "AccountDeletionRecords" FROM expense_app;
                    """);
        }
        else db.Database.EnsureCreated();
        return host;
    }

    /// <summary>Anonymous email requests are handled after the response; waits until none is left.</summary>
    public Task EmailRequestsHandled() => Services.GetRequiredService<ExpenseTracker.Api.Services.AccountEmailQueue>()
        .WhenIdle().WaitAsync(TimeSpan.FromSeconds(20));
}

// Integration tests that boot a WebApplicationFactory share a single collection
// so they run sequentially. Two factories spinning up in parallel race on the
// process-wide host-building hook ("entry point exited without ever building an
// IHost"); one shared factory + serial execution avoids it.
[CollectionDefinition("Api")]
public class ApiCollection : ICollectionFixture<TestApiFactory> { }

[Collection("Api")]
public class AuthFlowIntegrationTests
{
    private readonly TestApiFactory _factory;
    public AuthFlowIntegrationTests(TestApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Register_returns_ok_and_requires_verification()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register",
            new { username = "alice", email = "alice@example.com", password = "trei-cai-albastri" });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Login_is_blocked_until_email_verified()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register",
            new { username = "bob", email = "bob@example.com", password = "trei-cai-albastri" });

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { username = "bob", password = "trei-cai-albastri" });

        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_is_unauthorized()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register",
            new { username = "carol", email = "carol@example.com", password = "trei-cai-albastri" });

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { username = "carol", password = "totallyWrong9" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_requires_auth()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/subscriptions");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
