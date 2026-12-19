using System.ComponentModel.DataAnnotations;
namespace alealamia.Application.DTOs.Client
{
    public class ClientProfileDto
    {
        [StringLength(200)]
        public string? BusinessName { get; set; }
        [StringLength(200)]
        public string? BusinessType { get; set; }
        [StringLength(500)]
        public string? WebsiteUrl { get; set; }
    }
}