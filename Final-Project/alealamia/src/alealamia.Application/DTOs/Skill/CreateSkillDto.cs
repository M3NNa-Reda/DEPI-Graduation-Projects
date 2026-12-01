using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.Text;

namespace alealamia.Application.DTOs.Skill
{
    public class CreateSkillDto
    {
        [Required] [StringLength(200)]
        public string Name { get; set; } = string.Empty;
        [StringLength(500)]
        public string? Description { get; set; }
    }
}
