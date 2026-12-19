using System.ComponentModel.DataAnnotations;
namespace alealamia.Application.DTOs.Users
{
    public class UpdateMyAccountDto
    {
        [Required] [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;
        [Required] [StringLength(100)]
        public string LastName { get; set; } = string.Empty;
        [StringLength(30)]
        public string? PhoneNumber { get; set; }
    }
}