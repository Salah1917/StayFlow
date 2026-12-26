using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Notifications.Contracts;

namespace StayFlow.Modules.Notifications.Controllers;

[Route("api/notifications")]
public sealed class NotificationsController(
    INotificationsApi notifications) : NotificationsControllerBase
{
    [HttpGet]
    [ProducesResponseType<NotificationsListResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] bool? unread,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await notifications.GetNotificationsAsync(
            userId,
            unread,
            page,
            pageSize,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut("{notificationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAsRead(
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await notifications.MarkAsReadAsync(userId, notificationId, cancellationToken);
        return result.IsSuccess ? NoContent() : ProblemFor(result.Error);
    }

    [HttpPut("read-all")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await notifications.MarkAllAsReadAsync(userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
