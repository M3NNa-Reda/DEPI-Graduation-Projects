using alealamia.Application.DTOs.Support;
using alealamia.Domain.Enums;

namespace alealamia.Application.Interfaces.Services
{
    /// <summary>
    /// The support desk as a user or an admin sees it: who may open, read and answer a ticket.
    /// A ticket that is not yours (and you are not an admin) does not exist for you.
    /// </summary>
    public interface ISupportDeskService
    {
        Task<SupportTicketDto> OpenAsync(string userId, OpenSupportTicketRequest request);

        Task<IEnumerable<SupportTicketDto>> GetMineAsync(string userId);

        /// <summary>Admin view. Without a status, every ticket, newest first.</summary>
        Task<IEnumerable<SupportTicketDto>> GetAllAsync(SupportTicketStatus? status);

        /// <summary>The ticket with its messages, or null when it does not exist or is not the caller's.</summary>
        Task<SupportTicketDetailsDto?> GetAsync(int ticketId, string userId, bool isAdmin);

        Task<SupportMessageDto> ReplyAsync(int ticketId, string userId, bool isAdmin, SupportReplyRequest request);

        Task<SupportTicketDto> CloseAsync(int ticketId, string userId, bool isAdmin);

        Task<SupportTicketDto> UpdateStatusAsync(int ticketId, UpdateSupportTicketStatusDto dto);
    }
}
