using System.Text;

namespace ExpenseTracker.Api.Services;

/// <summary>Categories are free text; "Mâncare" and "mâncare " are the same one.</summary>
public static class CategoryKey
{
    public const string Uncategorized = "Altele";

    public static string From(string? category) => (category ?? "").Trim().Normalize(NormalizationForm.FormC).ToUpperInvariant();

    /// <summary>An empty category counts as "Altele" in budgets and reports.</summary>
    public static string OrUncategorized(string? category) => From(string.IsNullOrWhiteSpace(category) ? Uncategorized : category);
}
