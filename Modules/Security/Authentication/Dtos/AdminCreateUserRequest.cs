using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Modules.Security.Authentication.Dtos;

public class AdminCreateUserRequest
{
    [Required]
    [StringLength(50)]
    public string UserId { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 2)] 
    public string FullName { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string UserType { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool RequirePasswordSetup { get; set; } = true;
    [Required]
    [Phone]
    [StringLength(30)]
    public string tel { get; set; } = string.Empty;
    public int? ParentResourceId { get; set; }
}