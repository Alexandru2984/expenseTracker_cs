using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Api.Dtos;

public class AccountDto
{
    public string Username { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool EmailVerified { get; set; }
    public bool MfaEnabled { get; set; }
    public string? PendingEmail { get; set; }
    public DateTime? PendingEmailExpiresAt { get; set; }
    public int EmailRetryAfterSeconds { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ChangePasswordDto
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; set; } = string.Empty;

    /// <summary>Required when MFA is enabled.</summary>
    [StringLength(30)]
    public string? Code { get; set; }

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string NewPassword { get; set; } = string.Empty;
}

public class ChangeEmailDto
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; set; } = string.Empty;

    /// <summary>Required when MFA is enabled.</summary>
    [StringLength(30)]
    public string? Code { get; set; }

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

public class ConfirmEmailChangeDto
{
    [Required, RegularExpression("^[0-9A-Za-z][0-9A-Za-z -]{8,14}[0-9A-Za-z]$")]
    public string Code { get; set; } = string.Empty;
}
