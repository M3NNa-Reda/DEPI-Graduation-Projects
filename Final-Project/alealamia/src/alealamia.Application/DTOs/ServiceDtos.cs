using System.ComponentModel.DataAnnotations;
namespace alealamia.Application.DTOs.Services
{
    public class ServiceDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class CreateServiceDto
    {
        [Required] [StringLength(150)]
        public string Name { get; set; } = string.Empty;
        [Required] [StringLength(2000)]
        public string Description { get; set; } = string.Empty;
    }

    public class UpdateServiceDto
    {
        [Required] [StringLength(150)]
        public string Name { get; set; } = string.Empty;
        [Required] [StringLength(2000)]
        public string Description { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}