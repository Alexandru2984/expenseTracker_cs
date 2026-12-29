namespace ExpenseTracker.Api.Models;

/// <summary>The private calendar link of an account. Only a hash of its key is stored.</summary>
public sealed class CalendarFeed
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string KeyHash { get; set; } = "";
    public bool IncludeAmounts { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastReadAt { get; set; }
}
