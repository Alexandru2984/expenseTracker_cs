namespace ExpenseTracker.Api.Models;

/// <summary>A WebAuthn credential of an account. Optional: the password keeps working next to it.</summary>
public sealed class Passkey
{
    public const int MaximumPerAccount = 10, MaximumNameLength = 60;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public byte[] CredentialId { get; set; } = [];
    public byte[] PublicKey { get; set; } = [];
    public long SignatureCounter { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}

/// <summary>The options of one registration or sign-in. Deleted when it is answered, so it works once.</summary>
public sealed class PasskeyChallenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The account that registers a passkey. Null for a sign-in, which does not know the account yet.</summary>
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string Options { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
}
