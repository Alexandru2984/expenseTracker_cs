namespace ExpenseTracker.Api.Models;

public enum VerificationPurpose
{
    EmailVerification,
    PasswordReset,
    EmailChange,
    /// <summary>No code is sent: tells the owner that somebody registered with their address.</summary>
    RegistrationNotice
}

/// <summary>
/// A short-lived, single-use code emailed to the user. Only a server-keyed MAC of
/// the code is stored. The rows of the last 24 hours also bound how many emails an
/// account can cause (see VerificationService).
/// </summary>
public class VerificationCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public VerificationPurpose Purpose { get; set; }

    /// <summary>Server-keyed MAC, bound to the account, inbox and purpose.</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ConsumedAt { get; set; }

    public int Attempts { get; set; }
}
