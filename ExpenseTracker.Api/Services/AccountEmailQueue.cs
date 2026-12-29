using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Services;

/// <summary>
/// Sends security alerts, and handles the emails that anonymous requests ask for, after the response was sent. Neither the
/// answer nor its duration depends on whether the account exists. A restart drops waiting
/// requests; the user can ask again.
/// </summary>
public sealed class AccountEmailQueue(IServiceScopeFactory scopes, ILogger<AccountEmailQueue> logger) : BackgroundService
{
    private sealed record Request(VerificationPurpose Purpose, string? Username, string? Email, SecurityAlert? Alert = null);

    private readonly Channel<Request> _requests = Channel.CreateBounded<Request>(500);

    public void ForUsername(VerificationPurpose purpose, string username) => Add(new(purpose, username, null));

    public void ForEmail(VerificationPurpose purpose, string email) => Add(new(purpose, null, email));

    /// <summary>Tells the owner about a security event that is already committed.</summary>
    public void Alert(SecurityAlert alert) => Add(new(default, null, null, alert));

    private int _open;

    private void Add(Request request)
    {
        Interlocked.Increment(ref _open);
        if (_requests.Writer.TryWrite(request)) return;
        Interlocked.Decrement(ref _open);
        logger.LogWarning("Account email queue is full; dropped a {Request} request", request.Alert?.Kind.ToString() ?? request.Purpose.ToString());
    }

    /// <summary>For tests: completes when every accepted request was handled.</summary>
    public async Task WhenIdle() { while (Volatile.Read(ref _open) > 0) await Task.Delay(10); }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in _requests.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (request.Alert is { } alert)
                {
                    await scope.ServiceProvider.GetRequiredService<EmailService>().SendSecurityAlertAsync(alert);
                    continue;
                }
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var user = request.Username is not null
                    ? await db.FindUserByUsernameAsync(request.Username)
                    : await db.Users.FirstOrDefaultAsync(u => u.Email == request.Email, stoppingToken);
                if (user is not null)
                    await scope.ServiceProvider.GetRequiredService<VerificationService>().IssueAsync(user, request.Purpose);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sending a {Request} email failed", request.Alert?.Kind.ToString() ?? request.Purpose.ToString());
            }
            finally { Interlocked.Decrement(ref _open); }
        }
    }
}
