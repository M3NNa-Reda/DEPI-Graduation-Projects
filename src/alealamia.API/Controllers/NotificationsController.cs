using alealamia.API.Helpers.Extensions;
using alealamia.Application.DTOs.Notifications;
using alealamia.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers;

/// <summary>In-app notifications of the signed-in user. Someone else's notification answers 404.</summary>
[ApiController]
[Route("api/notifications")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notifications;

    public NotificationsController(INotificationService notifications) => _notifications = notifications;

    [HttpGet]
    public async Task<ActionResult<IEnumerable<NotificationDto>>> GetMine([FromQuery] bool unreadOnly = false, [FromQuery] int take = 50)
        => Ok(await _notifications.GetMineAsync(User.GetUserId(), unreadOnly, take));

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount()
        => Ok(new UnreadCountDto { Count = await _notifications.GetUnreadCountAsync(User.GetUserId()) });

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
        => await _notifications.MarkReadAsync(id, User.GetUserId()) ? NoContent() : NotFound();

    [HttpPost("read-all")]
    public async Task<ActionResult<UnreadCountDto>> ReadAll()
        => Ok(new UnreadCountDto { Count = await _notifications.MarkAllReadAsync(User.GetUserId()) });
}
