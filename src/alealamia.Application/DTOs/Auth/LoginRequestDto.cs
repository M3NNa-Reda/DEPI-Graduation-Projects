using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace alealamia.Application.DTOs.Auth
{
    public class LoginRequestDto
    {
        [StringLength(256)]
        public string Email { get; set; }
        [StringLength(128)]
        public string Password { get; set; }
    }
}
