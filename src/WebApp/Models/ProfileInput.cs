using System.ComponentModel.DataAnnotations;

namespace WebApp.Models;

public class ProfileInput
{
    [Required] public string Name { get; set; } = "";
    [Required] public string LastName { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    public string? Bio { get; set; }
    public string? Location { get; set; }
    public string? Interests { get; set; }
    public IFormFile? ProfilePicture { get; set; }
    [DataType(DataType.Password)] public string? CurrentPassword { get; set; }
}
