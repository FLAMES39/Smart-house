using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Modules.Security.Authentication.Dtos;

public sealed class ResetPasswordRequest
{
    [Required]
    [StringLength(50)]
    public string UserId { get; set; } = string.Empty;

    [Required]
    [StringLength(10, MinimumLength = 6)]
    public string Otp { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string DatabaseCode { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 8)]
    public string NewPassword { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}