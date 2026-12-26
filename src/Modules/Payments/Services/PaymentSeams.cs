using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Payments;

namespace StayFlow.Modules.Payments.Services;

public sealed class PaymentsOptions
{
    public const string SectionName = "Payments";

    public string WebhookSecret { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public int CheckoutHoldExtensionMinutes { get; set; } = 5;
}

public sealed record PaymentIntentResult(
    bool Succeeded,
    string? PaymentIntentId,
    string? ClientSecret,
    string? ErrorCode,
    string? ErrorMessage);

public interface IPaymentGateway
{
    Task<PaymentIntentResult> CreatePaymentIntentAsync(
        Guid bookingId,
        long amountMinorUnits,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
}

public sealed class StubPaymentGateway : IPaymentGateway
{
    private readonly ConcurrentDictionary<string, PaymentIntentResult> _intentsByKey = new(StringComparer.Ordinal);

    public int CreateCalls { get; private set; }
    public bool FailNext { get; set; }

    public Task<PaymentIntentResult> CreatePaymentIntentAsync(
        Guid bookingId,
        long amountMinorUnits,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CreateCalls++;

        if (FailNext)
        {
            FailNext = false;
            return Task.FromResult(new PaymentIntentResult(false, null, null, "gateway_error", "Gateway rejected request."));
        }

        var result = _intentsByKey.GetOrAdd(idempotencyKey, _ =>
        {
            var pi = $"pi_{bookingId:N}"[..27];
            return new PaymentIntentResult(true, pi, $"{pi}_secret_{Guid.NewGuid():N}"[..40], null, null);
        });

        return Task.FromResult(result);
    }
}

public interface IWebhookSignatureVerifier
{
    bool Verify(string payload, string signatureHeader, string secret);
}

/// <summary>
/// Verifies Stripe <c>Stripe-Signature: t=...,v1=...</c> HMAC-SHA256 signatures
/// when <see cref="PaymentsOptions.WebhookSecret"/> is configured.
/// </summary>
public sealed class StripeWebhookSignatureVerifier : IWebhookSignatureVerifier
{
    public bool Verify(string payload, string signatureHeader, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        string? timestamp = null;
        string? signatureV1 = null;

        foreach (var part in signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2)
            {
                continue;
            }

            if (kv[0] == "t")
            {
                timestamp = kv[1];
            }
            else if (kv[0] == "v1")
            {
                signatureV1 = kv[1];
            }
        }

        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signatureV1))
        {
            return false;
        }

        var signedPayload = $"{timestamp}.{payload}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var computedHex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();

        var a = Encoding.UTF8.GetBytes(computedHex);
        var b = Encoding.UTF8.GetBytes(signatureV1.ToLowerInvariant());
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}

public sealed class StubWebhookSignatureVerifier : IWebhookSignatureVerifier
{
    public bool Verify(string payload, string signatureHeader, string secret) =>
        !string.Equals(signatureHeader, "invalid", StringComparison.OrdinalIgnoreCase);
}

public interface IWebhookEventStore
{
    Task<bool> IsProcessedAsync(string eventId, CancellationToken cancellationToken = default);
    Task MarkProcessedAsync(string eventId, string type, CancellationToken cancellationToken = default);
}

public sealed record RefundInput(
    Guid PaymentId,
    Guid BookingId,
    long AmountMinorUnits,
    string Currency,
    string Reason,
    string IdempotencyKey);

public sealed record RefundOutcome(
    bool Succeeded,
    string? ProviderRefundId,
    string? ErrorCode,
    string? ErrorMessage);

public interface IRefundProcessor
{
    Task<RefundOutcome> RefundAsync(RefundInput input, CancellationToken cancellationToken = default);
}

public sealed class StubRefundProcessor : IRefundProcessor
{
    public int CallCount { get; private set; }
    public bool FailNextRefund { get; set; }

    public Task<RefundOutcome> RefundAsync(RefundInput input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;

        if (FailNextRefund)
        {
            FailNextRefund = false;
            return Task.FromResult(new RefundOutcome(false, null, "refund_failed", "Provider rejected refund."));
        }

        return Task.FromResult(new RefundOutcome(true, $"re_{Guid.NewGuid():N}"[..27], null, null));
    }
}

public sealed class DefaultBookingPaymentSeamStub : IBookingPaymentSeam
{
    public Task<Result<BookingCheckoutSnapshot>> GetForCheckoutAsync(Guid bookingId, Guid guestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<BookingCheckoutSnapshot>.Failure(new Error("booking_not_found", "Booking not found.", ErrorType.NotFound)));

    public Task<Result<DateTimeOffset>> ExtendHoldForCheckoutAsync(Guid bookingId, Guid guestId, TimeSpan extension, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<DateTimeOffset>.Failure(new Error("booking_not_found", "Booking not found.", ErrorType.NotFound)));

    public Task<Result<BookingCheckInWindowInfo>> GetCheckInWindowAsync(Guid bookingId, Guid guestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<BookingCheckInWindowInfo>.Failure(new Error("booking_not_found", "Booking not found.", ErrorType.NotFound)));
}

public sealed class DefaultHostPayoutMethodReaderStub : IHostPayoutMethodReader
{
    public Task<string?> GetPayoutMethodTokenAsync(Guid hostId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}

public sealed class DefaultPayoutProviderStub : IPayoutProvider
{
    public Task<PayoutResult> PayoutAsync(PayoutRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PayoutResult(true, $"po_{Guid.NewGuid():N}"[..20], null));
}

public sealed class NullOutboxStore : IOutboxStore
{
    public Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<OutboxMessage>> GetPendingBatchAsync(int batchSize, DateTimeOffset utcNow, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OutboxMessage>>([]);
    public Task<OutboxMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<OutboxMessage?>(null);
    public Task<PagedResult<OutboxMessage>> GetDeadLetteredAsync(int page, int pageSize, CancellationToken cancellationToken = default) => Task.FromResult(new PagedResult<OutboxMessage>([], page, pageSize, 0, 0));
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class NullOutboxJobScheduler : IOutboxJobScheduler
{
    public string EnqueueProcessMessage(Guid outboxMessageId) => string.Empty;
    public string EnqueueProcessPendingBatch() => string.Empty;
}
