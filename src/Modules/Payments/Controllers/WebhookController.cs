using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StayFlow.Modules.Payments.Contracts;
using StayFlow.Modules.Payments.Services;

namespace StayFlow.Modules.Payments.Controllers;

[Route("api/payments/webhook")]
[ApiController]
public sealed class WebhookController(
    IPaymentsApi payments,
    IWebhookSignatureVerifier verifier,
    IOptions<PaymentsOptions> options,
    ILogger<WebhookController> logger) : ControllerBase
{
    [HttpPost]
    [AllowAnonymous]
    [ProducesResponseType<WebhookResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(cancellationToken);

        var signature = Request.Headers["Stripe-Signature"].FirstOrDefault() ?? string.Empty;
        if (!verifier.Verify(payload, signature, options.Value.WebhookSecret))
        {
            logger.LogWarning("Rejected Stripe webhook due to invalid signature");
            return BadRequest(new { error = "invalid_signature" });
        }

        string? eventId = null;
        string? eventType = null;
        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.TryGetProperty("event_id", out var ei))
            {
                eventId = ei.GetString();
            }
            else if (doc.RootElement.TryGetProperty("id", out var idEl))
            {
                eventId = idEl.GetString();
            }

            if (doc.RootElement.TryGetProperty("type", out var t))
            {
                eventType = t.GetString();
            }
        }
        catch
        {
            return BadRequest(new { error = "invalid_payload" });
        }

        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType))
        {
            return BadRequest(new { error = "invalid_payload" });
        }

        var result = await payments.ProcessWebhookAsync(eventId, eventType, payload, cancellationToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : BadRequest(new { error = result.Error!.Code });
    }
}
