namespace ExpenseTracker.Api.Models;

public enum LedgerKind
{
    Expense,
    Income
}

/// <summary>Money that was spent or received on a day. Subscriptions are plans; this is what happened.</summary>
public class LedgerEntry
{
    // Client-generated idempotency key, scoped to the account.
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public LedgerKind Kind { get; set; }
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "RON";
    public string Category { get; set; } = "";
    /// <summary>Case-insensitive form of the category, for grouping and budgets. See CategoryKey.</summary>
    public string CategoryKey { get; set; } = "";
    public DateOnly OccurredOn { get; set; }
    public string Note { get; set; } = "";
    /// <summary>The subscription this pays for. The entry stays when the subscription is deleted.</summary>
    public Guid? SubscriptionId { get; set; }
    public SubscriptionItem? Subscription { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
