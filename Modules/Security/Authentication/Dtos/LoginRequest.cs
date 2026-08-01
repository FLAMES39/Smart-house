using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Modules.Security.Authentication.Dtos;

public class LoginRequest
{
    [Required]
    [StringLength(150)]
    public string UserNameOrEmail { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 6)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string DatabaseCode { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string AppCode { get; set; } = string.Empty;

    public bool RememberMe { get; set; }
}