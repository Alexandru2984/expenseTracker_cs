using System.ComponentModel.DataAnnotations;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Dtos;

public class LedgerEntryDto : IValidatableObject
{
    [Required, EnumDataType(typeof(LedgerKind))] public LedgerKind? Kind { get; set; }
    [Required(ErrorMessage = "Descrierea este obligatorie."), StringLength(100)] public string Title { get; set; } = "";
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Suma trebuie să fie între 0,01 și 1.000.000.")]
    public decimal Amount { get; set; }
    [Required, RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Valuta trebuie să aibă trei litere (RON, EUR, USD…).")]
    public string Currency { get; set; } = "RON";
    [StringLength(100)] public string? Category { get; set; } = "";
    [Required(ErrorMessage = "Data este obligatorie.")] public DateOnly? OccurredOn { get; set; }
    [StringLength(500)] public string? Note { get; set; } = "";

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(Title) || Title.Any(char.IsControl) || Category?.Any(char.IsControl) == true)
            yield return new ValidationResult("Descrierea este obligatorie, iar descrierea și categoria nu pot conține caractere de control.", [nameof(Title), nameof(Category)]);
        if (decimal.Round(Amount, 2) != Amount)
            yield return new ValidationResult("Suma poate avea maximum două zecimale.", [nameof(Amount)]);
        // One day of tolerance: the client's local date can be ahead of UTC.
        if (OccurredOn is { } date && (date.Year < 2000 || date > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)))
            yield return new ValidationResult("Data trebuie să fie între anul 2000 și azi.", [nameof(OccurredOn)]);
        if (Note?.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) == true)
            yield return new ValidationResult("Nota conține caractere nepermise.", [nameof(Note)]);
    }
}

public sealed class CreateLedgerEntryDto : LedgerEntryDto
{
    [Required] public Guid? Id { get; set; }
}

public sealed class UpdateLedgerEntryDto : LedgerEntryDto
{
    [Required] public Guid? Version { get; set; }
}

public sealed class ImportLedgerDto
{
    [Required, MinLength(1), MaxLength(1000)] public List<LedgerEntryDto> Items { get; set; } = [];
}

public sealed record LedgerEntryResponse(Guid Id, LedgerKind Kind, string Title, decimal Amount, string Currency, string Category,
    DateOnly OccurredOn, string Note, Guid? SubscriptionId, Guid Version, DateTime CreatedAt);
public sealed record LedgerTotal(string Currency, LedgerKind Kind, decimal Amount, int Count);
public sealed record LedgerPage(IReadOnlyList<LedgerEntryResponse> Items, int Total, IReadOnlyList<LedgerTotal> Totals);

/// <summary>Marks the current due date of a subscription as paid.</summary>
public sealed class PaySubscriptionDto : IValidatableObject
{
    /// <summary>Id of the ledger entry to create.</summary>
    [Required] public Guid? Id { get; set; }
    [Required] public DateOnly? ExpectedNextBillingDate { get; set; }
    [Required] public DateOnly? PaidOn { get; set; }
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Suma trebuie să fie între 0,01 și 1.000.000.")]
    public decimal Amount { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Id == Guid.Empty) yield return new ValidationResult("Identitatea plății este invalidă.", [nameof(Id)]);
        if (decimal.Round(Amount, 2) != Amount) yield return new ValidationResult("Suma poate avea maximum două zecimale.", [nameof(Amount)]);
        if (PaidOn is { } date && (date.Year < 2000 || date > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)))
            yield return new ValidationResult("Data plății trebuie să fie între anul 2000 și azi.", [nameof(PaidOn)]);
    }
}

public sealed class SkipSubscriptionDto
{
    [Required] public DateOnly? ExpectedNextBillingDate { get; set; }
}
