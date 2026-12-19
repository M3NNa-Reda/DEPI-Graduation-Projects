using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.Text;

namespace alealamia.Application.DTOs.Freelancer
{
    public class UpdateFreelancerProfileDto 
    {
        [Required] [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;
        [Required] [StringLength(100)]
        public string LastName { get; set; } = string.Empty;
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;
        [StringLength(2000)]
        public string About { get; set; } = string.Empty;
        [StringLength(500)]
        public string? ProfileImageUrl { get; set; }
        public List<int> SkillIds { get; set; } = new();
    }
}
