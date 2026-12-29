namespace ExpenseTracker.Api.Models;

public enum SecurityEventKind
{
    SignIn,
    NewBrowserSignIn,
    SignInBlocked,
    PasswordChanged,
    PasswordReset,
    EmailChanged,
    MfaEnabled,
    MfaDisabled,
    RecoveryCodesReplaced,
    FinanceTokenCreated,
    SignedOutEverywhere,
    PasskeyAdded,
    PasskeyRemoved,
    CalendarLinkCreated
}

/// <summary>What happened to the account's access, for its owner. No IP address and no raw User-Agent.</summary>
public class SecurityEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public SecurityEventKind Kind { get; set; }
    public string Device { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}
