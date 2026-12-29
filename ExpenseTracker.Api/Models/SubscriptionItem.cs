namespace ExpenseTracker.Api.Models;

public enum BillingPeriod
{
    Monthly,
    Yearly
}

public class SubscriptionItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public decimal Cost { get; set; }

    public string Currency { get; set; } = "RON";

    public BillingPeriod BillingPeriod { get; set; } = BillingPeriod.Monthly;

    public DateOnly NextBillingDate { get; set; }

    /// <summary>Original day of the month once the due date has moved; 0 until then. See SubscriptionSchedule.</summary>
    public int BillingDay { get; set; }

    /// <summary>Records the payment and moves the due date automatically on the day it is due.</summary>
    public bool AutoRecord { get; set; }

    public string Category { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public string Notes { get; set; } = string.Empty;
    public string ProviderUrl { get; set; } = string.Empty;
    public DateOnly? TrialEndsOn { get; set; }
    // Import identity is scoped to the owning account; never used as an entity ID/FK.
    public Guid? ImportSourceId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;
}

