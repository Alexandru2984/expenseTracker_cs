using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ExpenseTracker.Api.Models;

namespace ExpenseTracker.Api.Dtos;

/// <summary>The password again, plus an MFA code when MFA is on.</summary>
public class ProofDto
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; set; } = "";
    [StringLength(30)]
    public string? Code { get; set; }
}

public class PasskeyAnswerDto
{
    [Required]
    public Guid? Id { get; set; }
    [Required]
    public JsonElement? Credential { get; set; }
}

public sealed class RegisterPasskeyDto : PasskeyAnswerDto
{
    [StringLength(Passkey.MaximumNameLength)]
    public string? Name { get; set; }
}

public sealed class CreateCalendarFeedDto : ProofDto
{
    public bool IncludeAmounts { get; set; }
}
