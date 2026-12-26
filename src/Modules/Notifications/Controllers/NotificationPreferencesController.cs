using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StayFlow.Modules.Notifications.Contracts;

namespace StayFlow.Modules.Notifications.Controllers;

[Route("api/users/me/notification-settings")]
public sealed class NotificationPreferencesController(
    INotificationsApi notifications) : NotificationsControllerBase
{
    [HttpGet]
    [ProducesResponseType<NotificationPreferenceResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPreferences(CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await notifications.GetPreferencesAsync(userId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }

    [HttpPut]
    [ProducesResponseType<NotificationPreferenceResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePreferences(
        UpdateNotificationPreferencesRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result = await notifications.UpdatePreferencesAsync(userId, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ProblemFor(result.Error);
    }
}
