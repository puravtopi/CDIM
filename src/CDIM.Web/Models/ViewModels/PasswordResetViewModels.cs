using System.ComponentModel.DataAnnotations;

namespace CDIM.Web.Models.ViewModels;

public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Enter your e-mail address.")]
    [EmailAddress(ErrorMessage = "Enter a valid e-mail address.")]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;

    public bool Sent { get; set; }
}

public class ResetPasswordViewModel
{
    public string Token { get; set; } = string.Empty;

    /// <summary>False when the link is unknown, used or expired.</summary>
    public bool LinkValid { get; set; } = true;
    public string? MaskedEmail { get; set; }

    [Required(ErrorMessage = "Enter a new password.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm the new password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "The two passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
