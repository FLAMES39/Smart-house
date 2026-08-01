using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Modules.Security.Authentication.Dtos;

public class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string DatabaseCode { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string AppCode { get; set; } = string.Empty;
}