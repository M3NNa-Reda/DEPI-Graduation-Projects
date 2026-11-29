using System.ComponentModel.DataAnnotations;
namespace alealamia.Application.DTOs.Portfolio
{
    public class PortfolioItemDto
    {
        [Required] [StringLength(200)]
        public string Title { get; set; } = string.Empty;
        [StringLength(2000)]
        public string Description { get; set; } = string.Empty;
        [StringLength(500)]
        public string? ProjectUrl { get; set; }
    }
}
