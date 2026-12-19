using alealamia.Application.DTOs.Notifications;
using alealamia.Domain.Enums;

namespace alealamia.Application.Interfaces.Services
{
    public interface INotificationService
    {
        /// <summary>Creates an in-app notification for a user. Never throws for the caller's business flow.</summary>
        Task NotifyAsync(string userId, string title, string message, NotificationType type);

        Task<IEnumerable<NotificationDto>> GetMineAsync(string userId, bool unreadOnly, int take);
        Task<int> GetUnreadCountAsync(string userId);

        /// <summary>Returns false when the notification does not exist or belongs to someone else.</summary>
        Task<bool> MarkReadAsync(int notificationId, string userId);
        Task<int> MarkAllReadAsync(string userId);
    }
}
