using System.ComponentModel.DataAnnotations;
using alealamia.Domain.Enums;

namespace alealamia.Application.DTOs.Support
{
    /// <summary>What a user sends to open a ticket. The owner is always the signed-in user.</summary>
    public class OpenSupportTicketRequest
    {
        [Required] [StringLength(200)]
        public string Subject { get; set; } = string.Empty;

        public SupportPriority Priority { get; set; } = SupportPriority.Medium;

        [Required] [StringLength(4000)]
        public string InitialMessage { get; set; } = string.Empty;
    }

    /// <summary>A reply on a ticket. The sender is always the signed-in user.</summary>
    public class SupportReplyRequest
    {
        [Required] [StringLength(4000)]
        public string MessageText { get; set; } = string.Empty;

        [MaxLength(5)]
        public List<int> FileIds { get; set; } = new();
    }
}
