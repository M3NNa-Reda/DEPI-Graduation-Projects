using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.Text;

namespace alealamia.Application.DTOs.Identity
{
    public class CreateUserDto
    {
        [Required] [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;
        [Required] [StringLength(100)]
        public string LastName { get; set; } = string.Empty;
        [Required] [EmailAddress] [StringLength(256)]
        public string Email { get; set; } = string.Empty;
        [Required] [StringLength(128)]
        public string Password { get; set; } = string.Empty;
    }
}
