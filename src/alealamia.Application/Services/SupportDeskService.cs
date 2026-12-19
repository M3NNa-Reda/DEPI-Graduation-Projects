using alealamia.Application.DTOs.Support;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Enums;

namespace alealamia.Application.Services
{
    public class SupportDeskService : ISupportDeskService
    {
        private readonly ISupportTicketService _tickets;
        private readonly ISupportMessageService _messages;
        private readonly IFileService _files;

        public SupportDeskService(ISupportTicketService tickets, ISupportMessageService messages, IFileService files)
        {
            _tickets = tickets;
            _messages = messages;
            _files = files;
        }

        public Task<SupportTicketDto> OpenAsync(string userId, OpenSupportTicketRequest request)
            => _tickets.CreateAsync(new CreateSupportTicketDto
            {
                CreatedByUserId = userId,
                Subject = request.Subject,
                Priority = request.Priority,
                InitialMessage = request.InitialMessage
            });

        public Task<IEnumerable<SupportTicketDto>> GetMineAsync(string userId) => _tickets.GetByUserAsync(userId);

        public async Task<IEnumerable<SupportTicketDto>> GetAllAsync(SupportTicketStatus? status)
        {
            if (status.HasValue)
                return await _tickets.GetByStatusAsync(status.Value);

            var all = new List<SupportTicketDto>();
            foreach (var each in Enum.GetValues<SupportTicketStatus>())
                all.AddRange(await _tickets.GetByStatusAsync(each));

            return all.OrderByDescending(t => t.CreatedAt);
        }

        public async Task<SupportTicketDetailsDto?> GetAsync(int ticketId, string userId, bool isAdmin)
        {
            var ticket = await _tickets.GetDetailsAsync(ticketId);
            if (ticket is null)
                return null;

            return isAdmin || ticket.CreatedByUserId == userId ? ticket : null;
        }

        public async Task<SupportMessageDto> ReplyAsync(int ticketId, string userId, bool isAdmin, SupportReplyRequest request)
        {
            var ticket = await GetAsync(ticketId, userId, isAdmin)
                ?? throw new KeyNotFoundException($"Support ticket {ticketId} was not found.");

            var fileIds = request.FileIds.Distinct().ToList();
            foreach (var fileId in fileIds)
            {
                var file = await _files.GetByIdAsync(fileId);
                if (file is null || file.UploadedByUserId != userId)
                    throw new ArgumentException($"File {fileId} was not found among your uploads.");
            }

            var message = await _messages.SendAsync(new CreateSupportMessageDto
            {
                SupportTicketId = ticketId,
                SenderUserId = userId,
                MessageText = request.MessageText,
                FileIds = fileIds
            });

            // The first answer from the team means somebody is on it.
            if (isAdmin && ticket.Status == SupportTicketStatus.Open)
                await _tickets.UpdateStatusAsync(ticketId, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.InProgress });

            return message;
        }

        public async Task<SupportTicketDto> CloseAsync(int ticketId, string userId, bool isAdmin)
        {
            _ = await GetAsync(ticketId, userId, isAdmin)
                ?? throw new KeyNotFoundException($"Support ticket {ticketId} was not found.");

            return await _tickets.UpdateStatusAsync(ticketId, new UpdateSupportTicketStatusDto { Status = SupportTicketStatus.Closed });
        }

        public Task<SupportTicketDto> UpdateStatusAsync(int ticketId, UpdateSupportTicketStatusDto dto)
            => _tickets.UpdateStatusAsync(ticketId, dto);
    }
}
