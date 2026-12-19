using alealamia.Application.DTOs.Notifications;
using alealamia.Application.Interfaces.Repositories;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Entities;
using alealamia.Domain.Enums;
using Task = System.Threading.Tasks.Task;

namespace alealamia.Application.Services
{
    public class NotificationService : INotificationService
    {
        private const int MaxTake = 100;
        private const int MaxTitle = 200;
        private const int MaxMessage = 1000;

        private readonly IUnitOfWork _uow;
        private readonly TimeProvider _clock;

        public NotificationService(IUnitOfWork uow, TimeProvider clock)
        {
            _uow = uow;
            _clock = clock;
        }

        public async Task NotifyAsync(string userId, string title, string message, NotificationType type)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("A recipient is required.", nameof(userId));

            await _uow.Repository<Notification>().AddAsync(new Notification
            {
                UserId = userId,
                Title = Trim(title, MaxTitle),
                Message = Trim(message, MaxMessage),
                Type = type,
                IsRead = false,
                CreatedAt = _clock.GetUtcNow().UtcDateTime
            });
            await _uow.CompleteAsync();
        }

        public async Task<IEnumerable<NotificationDto>> GetMineAsync(string userId, bool unreadOnly, int take)
        {
            take = Math.Clamp(take, 1, MaxTake);
            var items = await _uow.Repository<Notification>()
                .FindByConditionAsync(n => n.UserId == userId && (!unreadOnly || !n.IsRead));

            return items.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
                .Take(take).Select(Map).ToList();
        }

        public async Task<int> GetUnreadCountAsync(string userId)
            => (await _uow.Repository<Notification>().FindByConditionAsync(n => n.UserId == userId && !n.IsRead)).Count();

        public async Task<bool> MarkReadAsync(int notificationId, string userId)
        {
            var repo = _uow.Repository<Notification>();
            var n = await repo.GetByIdAsync(notificationId);
            if (n is null || n.UserId != userId)
                return false;

            if (!n.IsRead)
            {
                n.IsRead = true;
                n.ReadAt = _clock.GetUtcNow().UtcDateTime;
                repo.Update(n);
                await _uow.CompleteAsync();
            }
            return true;
        }

        public async Task<int> MarkAllReadAsync(string userId)
        {
            var repo = _uow.Repository<Notification>();
            var unread = (await repo.FindByConditionAsync(n => n.UserId == userId && !n.IsRead)).ToList();
            if (unread.Count == 0)
                return 0;

            var now = _clock.GetUtcNow().UtcDateTime;
            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = now;
                repo.Update(n);
            }
            await _uow.CompleteAsync();
            return unread.Count;
        }

        private static string Trim(string? s, int max)
        {
            s = (s ?? string.Empty).Trim();
            return s.Length <= max ? s : s[..max];
        }

        private static NotificationDto Map(Notification n) => new()
        {
            Id = n.Id, Title = n.Title, Message = n.Message, Type = n.Type,
            IsRead = n.IsRead, CreatedAt = n.CreatedAt, ReadAt = n.ReadAt
        };
    }
}
