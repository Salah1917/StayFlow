using System.Diagnostics;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StayFlow.Modules.Payments.Contracts;
using StayFlow.Modules.Payments.Data;
using StayFlow.Modules.Payments.Domain;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Payments.Services;

public sealed class PaymentsManager(
    IPaymentsRepository repository,
    IBookingPaymentSeam bookingSeam,
    IPaymentGateway gateway,
    IRefundProcessor refundProcessor,
    IWebhookEventStore webhookEvents,
    IHostPayoutMethodReader payoutMethodReader,
    IPayoutProvider payoutProvider,
    IOutboxStore outboxStore,
    IOutboxEventSerializer outboxSerializer,
    IOutboxJobScheduler outboxScheduler,
    IEscrowMetrics escrowMetrics,
    ICorrelationContext correlationContext,
    IPublisher publisher,
    IClock clock,
    IOptions<PaymentsOptions> options,
    ILogger<PaymentsManager> logger) : IPaymentsApi
{
    public const int MaxPayoutFailureAlerts = 3;

    public async Task<Result<CheckoutResponse>> CreateCheckoutAsync(
        Guid guestId,
        CheckoutRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.BookingId == Guid.Empty)
        {
            return Fail<CheckoutResponse>("booking_id_required", "booking_id is required.", ErrorType.Validation);
        }

        var snapshotResult = await bookingSeam.GetForCheckoutAsync(request.BookingId, guestId, cancellationToken);
        if (!snapshotResult.IsSuccess)
        {
            return Fail<CheckoutResponse>(snapshotResult.Error!);
        }

        var snapshot = snapshotResult.Value;

        // Extend hold while payment / 3DS is in progress
        var extension = TimeSpan.FromMinutes(Math.Max(1, options.Value.CheckoutHoldExtensionMinutes));
        var extendResult = await bookingSeam.ExtendHoldForCheckoutAsync(request.BookingId, guestId, extension, cancellationToken);
        if (!extendResult.IsSuccess)
        {
            return Fail<CheckoutResponse>(extendResult.Error!);
        }

        var existing = await repository.FindByBookingIdAsync(snapshot.BookingId, cancellationToken);
        if (existing is not null && !string.IsNullOrWhiteSpace(existing.PaymentIntentId) && !string.IsNullOrWhiteSpace(existing.ClientSecret))
        {
            return Result<CheckoutResponse>.Success(new CheckoutResponse(
                existing.Id,
                existing.BookingId,
                existing.ClientSecret,
                existing.PaymentIntentId,
                existing.GrossAmount,
                existing.Currency));
        }

        var now = clock.UtcNow;
        var hostShare = snapshot.AccommodationSubtotal + snapshot.CleaningFee - snapshot.HostServiceFee;
        var platformFee = snapshot.GuestServiceFee + snapshot.HostServiceFee;

        Payment payment;
        if (existing is null)
        {
            var created = Payment.CreatePending(
                snapshot.BookingId,
                snapshot.GuestId,
                snapshot.HostId,
                snapshot.TotalAmount,
                hostShare,
                platformFee,
                snapshot.Currency,
                now);

            if (!created.IsSuccess)
            {
                return Fail<CheckoutResponse>(created.Error!);
            }

            payment = created.Value;
            await repository.AddPaymentAsync(payment, cancellationToken);
        }
        else
        {
            payment = existing;
        }

        var intent = await gateway.CreatePaymentIntentAsync(
            snapshot.BookingId,
            snapshot.TotalAmount,
            snapshot.Currency,
            idempotencyKey: snapshot.BookingId.ToString("N"),
            cancellationToken);

        if (!intent.Succeeded || string.IsNullOrWhiteSpace(intent.PaymentIntentId) || string.IsNullOrWhiteSpace(intent.ClientSecret))
        {
            logger.LogWarning(
                "Checkout PaymentIntent creation failed for booking {BookingId} (error={ErrorCode})",
                snapshot.BookingId,
                intent.ErrorCode ?? "payment_intent_failed");
            return Fail<CheckoutResponse>(
                intent.ErrorCode ?? "payment_intent_failed",
                intent.ErrorMessage ?? "Failed to initialize Stripe PaymentIntent.",
                ErrorType.Failure);
        }

        payment.SetPaymentIntent(intent.PaymentIntentId, intent.ClientSecret, now);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Initialized checkout PaymentIntent {PaymentIntentId} for booking {BookingId} amount {Amount} {Currency}",
            payment.PaymentIntentId,
            payment.BookingId,
            payment.GrossAmount,
            payment.Currency);

        return Result<CheckoutResponse>.Success(new CheckoutResponse(
            payment.Id,
            payment.BookingId,
            payment.ClientSecret!,
            payment.PaymentIntentId!,
            payment.GrossAmount,
            payment.Currency));
    }

    public async Task<Result<WebhookResult>> ProcessWebhookAsync(
        string eventId,
        string eventType,
        string payload,
        CancellationToken cancellationToken = default)
    {
        if (await webhookEvents.IsProcessedAsync(eventId, cancellationToken))
        {
            logger.LogInformation("Skipped duplicate webhook event {EventId} ({EventType})", eventId, eventType);
            return Result<WebhookResult>.Success(new WebhookResult(eventId, Processed: false, Duplicate: true));
        }

        var (paymentIntentId, bookingId, failureReason, refundAmount) = ParseWebhookFields(payload);
        var payment = await ResolvePaymentAsync(paymentIntentId, bookingId, cancellationToken);
        if (payment is null)
        {
            logger.LogWarning(
                "Webhook event {EventId} ({EventType}) could not resolve matching payment for booking {BookingId}",
                eventId,
                eventType,
                bookingId);
            return Fail<WebhookResult>("payment_not_found", "Matching payment record was not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;

        switch (eventType)
        {
            case "payment_intent.succeeded":
            {
                if (payment.Status == PaymentStatus.Pending)
                {
                    var transition = payment.ApplyTransition(PaymentTrigger.WebhookSucceeded, now);
                    if (!transition.IsSuccess)
                    {
                        return Fail<WebhookResult>(transition.Error!);
                    }
                }

                await AppendLedgerIdempotentAsync(
                    EscrowLedgerFactory.BuildCaptureEntries(payment, eventId, now),
                    cancellationToken);

                await repository.SaveChangesAsync(cancellationToken);

                await EnqueueOutboxEventAsync(
                    new PaymentSucceeded(
                        payment.Id,
                        payment.BookingId,
                        payment.GuestId,
                        payment.HostId,
                        payment.GrossAmount,
                        payment.Currency,
                        now),
                    now,
                    cancellationToken);

                logger.LogInformation(
                    "Webhook {EventId} captured payment {PaymentId} (booking {BookingId}) into {Status} ({Amount} {Currency})",
                    eventId,
                    payment.Id,
                    payment.BookingId,
                    payment.Status,
                    payment.GrossAmount,
                    payment.Currency);
                break;
            }

            case "payment_intent.payment_failed":
            {
                if (payment.Status == PaymentStatus.Pending)
                {
                    payment.ApplyTransition(PaymentTrigger.WebhookFailed, now, failureReason: failureReason);
                    await repository.SaveChangesAsync(cancellationToken);
                }

                logger.LogWarning(
                    "Payment failed for booking {BookingId} (PaymentId {PaymentId}): {Reason}",
                    payment.BookingId,
                    payment.Id,
                    failureReason ?? "unknown");
                break;
            }

            case "charge.refunded":
            {
                var effectiveRefund = refundAmount > 0 ? refundAmount : payment.RefundedAmount;
                if (effectiveRefund > 0)
                {
                    await AppendLedgerIdempotentAsync(
                        EscrowLedgerFactory.BuildRefundDisbursementEntries(
                            payment.Id,
                            payment.BookingId,
                            payment.HostId,
                            effectiveRefund,
                            payment.Currency,
                            eventId,
                            now),
                        cancellationToken);

                    await repository.SaveChangesAsync(cancellationToken);

                    await EnqueueOutboxEventAsync(
                        new PaymentRefunded(
                            payment.Id,
                            payment.BookingId,
                            payment.GuestId,
                            effectiveRefund,
                            payment.Currency,
                            now),
                        now,
                        cancellationToken);
                }
                break;
            }

            default:
                logger.LogInformation("Ignored unhandled webhook event type {EventType} ({EventId})", eventType, eventId);
                break;
        }

        await webhookEvents.MarkProcessedAsync(eventId, eventType, cancellationToken);
        return Result<WebhookResult>.Success(new WebhookResult(eventId, Processed: true, Duplicate: false));
    }

    public async Task HandleBookingCheckedInAsync(
        BookingCheckedIn notification,
        CancellationToken cancellationToken = default)
    {
        var payment = await repository.FindByBookingIdAsync(notification.BookingId, cancellationToken);
        if (payment is null || payment.Status != PaymentStatus.Held)
        {
            return;
        }

        var releaseAt = notification.OccurredAt.AddHours(24);
        var transition = payment.ApplyTransition(PaymentTrigger.BookingCheckedIn, clock.UtcNow, releaseAt: releaseAt);
        if (!transition.IsSuccess)
        {
            return;
        }

        await repository.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Scheduled escrow release for payment {PaymentId} (booking {BookingId}) at {ReleaseAt}",
            payment.Id,
            payment.BookingId,
            releaseAt);
    }

    public async Task HandleRefundRequestAsync(
        Guid bookingId,
        long refundAmount,
        string reason,
        string sourceEventId,
        CancellationToken cancellationToken = default)
    {
        if (refundAmount <= 0)
        {
            return;
        }

        var payment = await repository.FindByBookingIdAsync(bookingId, cancellationToken);
        if (payment is null || payment.Status is PaymentStatus.Pending or PaymentStatus.Failed or PaymentStatus.Refunded)
        {
            return;
        }

        await ExecuteRefundAndWriteLedgerAsync(payment, refundAmount, reason, sourceEventId, cancellationToken);
    }

    public async Task<int> ReleaseDueEscrowsAsync(int batchSize = 50, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var duePayments = await repository.GetDueEscrowReleasesAsync(now, batchSize, cancellationToken);

        if (duePayments.Count == 0)
        {
            escrowMetrics.SetEscrowReleaseLagSeconds(0);
            return 0;
        }

        var oldestReleaseAt = duePayments.Min(p => p.ReleaseAt) ?? now;
        escrowMetrics.SetEscrowReleaseLagSeconds(Math.Max(0, (now - oldestReleaseAt).TotalSeconds));

        var releasedCount = 0;
        foreach (var payment in duePayments)
        {
            var released = await TryReleaseSinglePaymentAsync(payment, $"release:{payment.Id:N}", now, cancellationToken);
            if (released)
            {
                releasedCount++;
            }
        }

        return releasedCount;
    }

    public async Task<bool> TryReleaseSinglePaymentAsync(
        Payment payment,
        string sourceEventId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (payment.Status is not (PaymentStatus.ReleaseScheduled or PaymentStatus.OnHold or PaymentStatus.PartiallyRefunded))
        {
            return false;
        }

        if (await repository.HasOpenDisputeForBookingAsync(payment.BookingId, cancellationToken))
        {
            return false;
        }

        var entries = await repository.GetLedgerEntriesForPaymentAsync(payment.Id, cancellationToken);
        var pendingHostBalance = -entries
            .Where(e => e.Account == LedgerAccount.HostPayablePending)
            .Sum(e => e.Amount);

        if (pendingHostBalance > 0)
        {
            await AppendLedgerIdempotentAsync(
                EscrowLedgerFactory.BuildReleaseEntries(
                    payment.Id,
                    payment.BookingId,
                    payment.HostId,
                    pendingHostBalance,
                    payment.Currency,
                    sourceEventId,
                    now),
                cancellationToken);
        }

        var trigger = payment.Status == PaymentStatus.OnHold
            ? PaymentTrigger.DisputeResolveRelease
            : PaymentTrigger.EscrowReleaseDue;

        var transition = payment.ApplyTransition(trigger, now);
        if (!transition.IsSuccess)
        {
            return false;
        }

        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent worker already released payment {PaymentId}", payment.Id);
            return false;
        }

        await publisher.Publish(
            new EscrowReleased(payment.Id, payment.BookingId, payment.HostId, pendingHostBalance, payment.Currency, now),
            cancellationToken);

        logger.LogInformation(
            "Released escrow for payment {PaymentId} (booking {BookingId}) host_share={HostShare} {Currency}",
            payment.Id,
            payment.BookingId,
            pendingHostBalance,
            payment.Currency);

        return true;
    }

    public async Task<int> RunWeeklyPayoutsAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var hostIds = await repository.GetHostIdsWithAvailableBalanceAsync(cancellationToken);
        var payoutsCompleted = 0;

        foreach (var hostId in hostIds)
        {
            var token = await payoutMethodReader.GetPayoutMethodTokenAsync(hostId, cancellationToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                logger.LogInformation("Skipping payout for host {HostId}: no payout method configured", hostId);
                continue;
            }

            var hostEntries = await repository.GetLedgerEntriesForHostAsync(hostId, null, null, cancellationToken);
            var available = -hostEntries
                .Where(e => e.Account == LedgerAccount.HostPayableAvailable)
                .Sum(e => e.Amount);

            if (available <= 0)
            {
                continue;
            }

            var currency = hostEntries.FirstOrDefault()?.Currency ?? Money.DefaultCurrency;
            var idempotencyKey = $"payout:{hostId:N}:{now:yyyyMMddHHmmss}";
            var payout = HostPayout.CreatePending(hostId, available, currency, token, idempotencyKey, now);
            await repository.AddPayoutAsync(payout, cancellationToken);

            var result = await payoutProvider.PayoutAsync(
                new PayoutRequest(hostId, available, currency, token, idempotencyKey),
                cancellationToken);

            if (!result.Succeeded || string.IsNullOrWhiteSpace(result.ExternalTransferId))
            {
                var priorFailures = await repository.FindLatestFailedPayoutForHostAsync(hostId, cancellationToken);
                var totalFailures = (priorFailures?.FailureCount ?? 0) + payout.RecordFailure(result.FailureReason ?? "payout_failed");
                await repository.SaveChangesAsync(cancellationToken);

                if (totalFailures >= MaxPayoutFailureAlerts)
                {
                    logger.LogError(
                        "ALERT: Host {HostId} payout failed {FailureCount} times (last error: {Reason})",
                        hostId,
                        totalFailures,
                        result.FailureReason);
                }
                else
                {
                    logger.LogWarning(
                        "Payout failed for host {HostId} (attempt {FailureCount}): {Reason}",
                        hostId,
                        totalFailures,
                        result.FailureReason);
                }

                continue;
            }

            payout.MarkSucceeded(result.ExternalTransferId, now);

            var releasedPayments = await repository.GetReleasedPaymentsForHostAsync(hostId, cancellationToken);
            foreach (var p in releasedPayments)
            {
                var pEntries = await repository.GetLedgerEntriesForPaymentAsync(p.Id, cancellationToken);
                var availForPayment = -pEntries
                    .Where(e => e.Account == LedgerAccount.HostPayableAvailable)
                    .Sum(e => e.Amount);

                if (availForPayment > 0)
                {
                    await AppendLedgerIdempotentAsync(
                        EscrowLedgerFactory.BuildPayoutEntries(
                            p.Id,
                            p.BookingId,
                            hostId,
                            availForPayment,
                            p.Currency,
                            $"payout:{payout.Id:N}",
                            now),
                        cancellationToken);
                }

                p.ApplyTransition(PaymentTrigger.PayoutCompleted, now);
            }

            await repository.SaveChangesAsync(cancellationToken);
            payoutsCompleted++;

            await publisher.Publish(
                new PayoutCompleted(payout.Id, hostId, available, currency, result.ExternalTransferId, now),
                cancellationToken);

            logger.LogInformation(
                "Completed payout {PayoutId} for host {HostId} amount {Amount} {Currency} (transfer={ExternalTransferId})",
                payout.Id,
                hostId,
                available,
                currency,
                result.ExternalTransferId);
        }

        logger.LogInformation("Weekly payout run finished: {PayoutsCompleted} payout(s) across {HostCount} host(s)", payoutsCompleted, hostIds.Count);
        return payoutsCompleted;
    }

    public async Task<Result<HostEarningsSummaryResponse>> GetHostEarningsAsync(
        Guid hostId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        var entries = await repository.GetLedgerEntriesForHostAsync(hostId, from, to, cancellationToken);
        var pending = -entries.Where(e => e.Account == LedgerAccount.HostPayablePending).Sum(e => e.Amount);
        var available = -entries.Where(e => e.Account == LedgerAccount.HostPayableAvailable).Sum(e => e.Amount);
        var paidOut = entries.Where(e => e.EntryType == LedgerEntryType.PayoutHostAvailableDebit).Sum(e => e.Amount);
        var totalEarned = Math.Max(0, available) + Math.Max(0, paidOut);
        var currency = entries.FirstOrDefault()?.Currency ?? Money.DefaultCurrency;

        return Result<HostEarningsSummaryResponse>.Success(new HostEarningsSummaryResponse(
            Math.Max(0, pending),
            Math.Max(0, available),
            Math.Max(0, paidOut),
            totalEarned,
            currency));
    }

    public async Task<Result<PagedResult<HostEarningsTransactionResponse>>> GetHostTransactionsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var (items, total) = await repository.GetHostPaymentsAsync(hostId, page, pageSize, cancellationToken);
        var mapped = items.Select(p => new HostEarningsTransactionResponse(
            p.Id,
            p.BookingId,
            p.CreatedAt,
            p.GrossAmount,
            p.PlatformFeeAmount,
            p.HostShareAmount,
            p.RefundedAmount,
            p.Currency,
            PaymentStateMachine.ToSnakeCase(p.Status))).ToArray();

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<HostEarningsTransactionResponse>>.Success(
            new PagedResult<HostEarningsTransactionResponse>(mapped, page, pageSize, total, totalPages));
    }

    public async Task<Result<PagedResult<HostPayoutResponse>>> GetHostPayoutsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var (items, total) = await repository.GetHostPayoutsAsync(hostId, page, pageSize, cancellationToken);
        var mapped = items.Select(p => new HostPayoutResponse(
            p.Id,
            p.Amount,
            p.Currency,
            p.Status.ToString().ToLowerInvariant(),
            p.ExternalTransferId,
            p.FailureCount,
            p.LastError,
            p.CreatedAt,
            p.CompletedAt)).ToArray();

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<HostPayoutResponse>>.Success(
            new PagedResult<HostPayoutResponse>(mapped, page, pageSize, total, totalPages));
    }

    public async Task<Result<DisputeResponse>> ReportIssueAsync(
        Guid bookingId,
        Guid guestId,
        ReportIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Description))
        {
            return Fail<DisputeResponse>("description_required", "A dispute description is required.", ErrorType.Validation);
        }

        var checkInResult = await bookingSeam.GetCheckInWindowAsync(bookingId, guestId, cancellationToken);
        if (!checkInResult.IsSuccess)
        {
            return Fail<DisputeResponse>(checkInResult.Error!);
        }

        var info = checkInResult.Value;
        var now = clock.UtcNow;
        if (now < info.CheckInInstantUtc || now > info.CheckInInstantUtc.AddHours(24))
        {
            return Fail<DisputeResponse>(
                "dispute_window_closed",
                "Issues can only be reported within 24 hours of check-in.",
                ErrorType.Validation);
        }

        var existingDispute = await repository.FindDisputeByBookingIdAsync(bookingId, cancellationToken);
        if (existingDispute is not null)
        {
            return Fail<DisputeResponse>("dispute_already_exists", "A dispute has already been opened for this booking.", ErrorType.Conflict);
        }

        var payment = await repository.FindByBookingIdAsync(bookingId, cancellationToken);
        if (payment is null)
        {
            return Fail<DisputeResponse>("payment_not_found", "No payment found for this booking.", ErrorType.NotFound);
        }

        var transition = payment.ApplyTransition(PaymentTrigger.DisputeOpened, now);
        if (!transition.IsSuccess)
        {
            return Fail<DisputeResponse>(transition.Error!);
        }

        var photosJson = JsonSerializer.Serialize(request.PhotoUrls ?? []);
        Dispute dispute;
        try
        {
            dispute = Dispute.Open(bookingId, payment.Id, guestId, info.HostId, request.Description, photosJson, now);
        }
        catch (DomainException ex)
        {
            return Fail<DisputeResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await repository.AddDisputeAsync(dispute, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        await publisher.Publish(
            new DisputeOpened(dispute.Id, bookingId, guestId, info.HostId, dispute.Description, now),
            cancellationToken);

        logger.LogInformation("Guest {GuestId} opened dispute {DisputeId} on booking {BookingId}", guestId, dispute.Id, bookingId);
        return Result<DisputeResponse>.Success(MapDispute(dispute));
    }

    public async Task<Result<PagedResult<DisputeResponse>>> GetAdminDisputesAsync(
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var (items, total) = await repository.GetDisputesAsync(status, page, pageSize, cancellationToken);
        var mapped = items.Select(MapDispute).ToArray();
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);

        return Result<PagedResult<DisputeResponse>>.Success(
            new PagedResult<DisputeResponse>(mapped, page, pageSize, total, totalPages));
    }

    public async Task<Result<DisputeResponse>> ResolveDisputeAsync(
        Guid disputeId,
        Guid adminUserId,
        ResolveDisputeRequest request,
        CancellationToken cancellationToken = default)
    {
        var dispute = await repository.FindDisputeByIdAsync(disputeId, cancellationToken);
        if (dispute is null)
        {
            return Fail<DisputeResponse>("dispute_not_found", "Dispute not found.", ErrorType.NotFound);
        }

        if (dispute.Status != DisputeStatus.Open)
        {
            return Fail<DisputeResponse>("dispute_already_resolved", "Dispute has already been resolved.", ErrorType.Conflict);
        }

        var payment = await repository.FindByIdAsync(dispute.PaymentId, cancellationToken);
        if (payment is null)
        {
            return Fail<DisputeResponse>("payment_not_found", "Payment not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        var resolutionText = (request?.Resolution ?? string.Empty).Trim().ToLowerInvariant();
        DisputeResolutionKind kind;
        long refundAmount = 0;

        switch (resolutionText)
        {
            case "release":
                kind = DisputeResolutionKind.Release;
                dispute.Resolve(kind, 0L, adminUserId, request?.Notes, now);
                await repository.SaveChangesAsync(cancellationToken);
                await TryReleaseSinglePaymentAsync(payment, $"dispute:{dispute.Id:N}", now, cancellationToken);
                break;

            case "refund_full":
                kind = DisputeResolutionKind.RefundFull;
                refundAmount = payment.GrossAmount - payment.RefundedAmount;
                dispute.Resolve(kind, refundAmount, adminUserId, request?.Notes, now);
                await ExecuteRefundAndWriteLedgerAsync(
                    payment,
                    refundAmount,
                    $"Dispute {dispute.Id} full refund",
                    $"dispute:{dispute.Id:N}",
                    cancellationToken,
                    fromDispute: true);
                break;

            case "refund_partial":
                var remainingGross = payment.GrossAmount - payment.RefundedAmount;
                if (!request?.Amount.HasValue == true || request!.Amount!.Value <= 0 || request.Amount.Value >= remainingGross)
                {
                    return Fail<DisputeResponse>(
                        "invalid_partial_refund_amount",
                        $"Partial refund amount must be between 1 and {remainingGross - 1} minor units.",
                        ErrorType.Validation);
                }
                kind = DisputeResolutionKind.RefundPartial;
                refundAmount = request.Amount.Value;
                dispute.Resolve(kind, refundAmount, adminUserId, request.Notes, now);
                await ExecuteRefundAndWriteLedgerAsync(
                    payment,
                    refundAmount,
                    $"Dispute {dispute.Id} partial refund",
                    $"dispute:{dispute.Id:N}",
                    cancellationToken,
                    fromDispute: true);
                break;

            default:
                return Fail<DisputeResponse>(
                    "invalid_resolution",
                    "Resolution must be 'release', 'refund_full', or 'refund_partial'.",
                    ErrorType.Validation);
        }

        await publisher.Publish(
            new DisputeResolved(dispute.Id, dispute.BookingId, dispute.GuestId, dispute.HostId, resolutionText, refundAmount, payment.Currency, now),
            cancellationToken);

        logger.LogInformation(
            "Admin {AdminUserId} resolved dispute {DisputeId} with {Resolution} (refund={RefundAmount})",
            adminUserId,
            dispute.Id,
            resolutionText,
            refundAmount);

        return Result<DisputeResponse>.Success(MapDispute(dispute));
    }

    // ==================== Internal Helpers ====================

    private async Task ExecuteRefundAndWriteLedgerAsync(
        Payment payment,
        long refundAmount,
        string reason,
        string sourceEventId,
        CancellationToken cancellationToken,
        bool fromDispute = false)
    {
        var now = clock.UtcNow;
        var remainingGross = payment.GrossAmount - payment.RefundedAmount;
        var clampedRefund = Math.Min(refundAmount, remainingGross);
        if (clampedRefund <= 0)
        {
            return;
        }

        var outcome = await refundProcessor.RefundAsync(
            new RefundInput(payment.Id, payment.BookingId, clampedRefund, payment.Currency, reason, sourceEventId),
            cancellationToken);

        if (!outcome.Succeeded)
        {
            await repository.AddRefundAsync(Refund.CreateFailed(payment.Id, payment.BookingId, clampedRefund, payment.Currency, reason, now), cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
            logger.LogError(
                "Refund failed for payment {PaymentId} (booking {BookingId}) amount {RefundAmount} {Currency}: {Reason}",
                payment.Id,
                payment.BookingId,
                clampedRefund,
                payment.Currency,
                reason);
            return;
        }

        var isFull = clampedRefund == remainingGross;
        var trigger = fromDispute
            ? (isFull ? PaymentTrigger.DisputeResolveFullRefund : PaymentTrigger.DisputeResolvePartialRefund)
            : (isFull ? PaymentTrigger.FullRefund : PaymentTrigger.PartialRefund);

        var transition = payment.ApplyTransition(trigger, now, additionalRefundAmount: clampedRefund);
        if (!transition.IsSuccess)
        {
            return;
        }

        var entries = await repository.GetLedgerEntriesForPaymentAsync(payment.Id, cancellationToken);
        var remainingHostPending = -entries.Where(e => e.Account == LedgerAccount.HostPayablePending).Sum(e => e.Amount);
        var remainingHostAvailable = -entries.Where(e => e.Account == LedgerAccount.HostPayableAvailable).Sum(e => e.Amount);

        await AppendLedgerIdempotentAsync(
            EscrowLedgerFactory.BuildRefundAllocationEntries(
                payment.Id,
                payment.BookingId,
                payment.HostId,
                clampedRefund,
                remainingHostPending,
                remainingHostAvailable,
                payment.Currency,
                sourceEventId,
                now),
            cancellationToken);

        await repository.AddRefundAsync(
            Refund.CreateSucceeded(payment.Id, payment.BookingId, clampedRefund, payment.Currency, reason, outcome.ProviderRefundId!, now),
            cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Refunded {RefundAmount} {Currency} on payment {PaymentId} (booking {BookingId}, status={Status}, refund_ref={ProviderRefundId})",
            clampedRefund,
            payment.Currency,
            payment.Id,
            payment.BookingId,
            payment.Status,
            outcome.ProviderRefundId);
    }

    private async Task AppendLedgerIdempotentAsync(
        IReadOnlyList<EscrowLedgerEntry> candidates,
        CancellationToken cancellationToken)
    {
        var toAdd = new List<EscrowLedgerEntry>(candidates.Count);
        foreach (var entry in candidates)
        {
            if (!await repository.LedgerEntryExistsAsync(entry.PaymentId, entry.EntryType, entry.SourceEventId, cancellationToken))
            {
                toAdd.Add(entry);
            }
        }

        if (toAdd.Count > 0)
        {
            await repository.AddLedgerEntriesAsync(toAdd, cancellationToken);
        }
    }

    private async Task EnqueueOutboxEventAsync<TEvent>(
        TEvent evt,
        DateTimeOffset now,
        CancellationToken cancellationToken) where TEvent : notnull
    {
        var msg = OutboxMessage.Create(
            Guid.NewGuid(),
            typeof(TEvent).AssemblyQualifiedName!,
            outboxSerializer.Serialize(evt),
            now,
            correlationContext.CorrelationId,
            Activity.Current?.Id,
            Activity.Current?.TraceStateString);

        await outboxStore.EnqueueAsync(msg, cancellationToken);
        await outboxStore.SaveChangesAsync(cancellationToken);
        outboxScheduler.EnqueueProcessMessage(msg.Id);
    }

    private async Task<Payment?> ResolvePaymentAsync(
        string? paymentIntentId,
        Guid? bookingId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(paymentIntentId))
        {
            var byIntent = await repository.FindByPaymentIntentIdAsync(paymentIntentId, cancellationToken);
            if (byIntent is not null)
            {
                return byIntent;
            }
        }

        if (bookingId.HasValue && bookingId.Value != Guid.Empty)
        {
            return await repository.FindByBookingIdAsync(bookingId.Value, cancellationToken);
        }

        return null;
    }

    private static (string? PaymentIntentId, Guid? BookingId, string? FailureReason, long RefundAmount) ParseWebhookFields(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            string? pi = root.TryGetProperty("payment_intent_id", out var piEl) ? piEl.GetString() : null;
            Guid? bookingId = root.TryGetProperty("booking_id", out var bEl) && Guid.TryParse(bEl.GetString(), out var bg) ? bg : null;
            string? reason = root.TryGetProperty("failure_reason", out var rEl) ? rEl.GetString() : null;
            long refundAmount = root.TryGetProperty("refund_amount", out var rfEl) && rfEl.TryGetInt64(out var rf) ? rf : 0L;

            if (root.TryGetProperty("data", out var data) && data.TryGetProperty("object", out var obj))
            {
                if (string.IsNullOrWhiteSpace(pi) && obj.TryGetProperty("id", out var objId))
                {
                    var idStr = objId.GetString();
                    if (idStr is not null && idStr.StartsWith("pi_", StringComparison.Ordinal))
                    {
                        pi = idStr;
                    }
                }
                if (string.IsNullOrWhiteSpace(pi) && obj.TryGetProperty("payment_intent", out var objPi))
                {
                    pi = objPi.GetString();
                }
                if (!bookingId.HasValue && obj.TryGetProperty("metadata", out var meta)
                    && meta.TryGetProperty("booking_id", out var metaBooking)
                    && Guid.TryParse(metaBooking.GetString(), out var mbg))
                {
                    bookingId = mbg;
                }
                if (refundAmount == 0 && obj.TryGetProperty("amount_refunded", out var amtRef) && amtRef.TryGetInt64(out var ar))
                {
                    refundAmount = ar;
                }
            }

            return (pi, bookingId, reason, refundAmount);
        }
        catch
        {
            return (null, null, null, 0L);
        }
    }

    private static DisputeResponse MapDispute(Dispute d)
    {
        var photos = JsonSerializer.Deserialize<IReadOnlyList<string>>(d.PhotoUrlsJson) ?? [];
        return new DisputeResponse(
            d.Id,
            d.BookingId,
            d.PaymentId,
            d.GuestId,
            d.HostId,
            d.Description,
            photos,
            d.Status.ToString().ToLowerInvariant(),
            d.Resolution?.ToString().ToLowerInvariant(),
            d.RefundAmount,
            d.ResolvedByAdminId,
            d.AdminNotes,
            d.CreatedAt,
            d.ResolvedAt);
    }

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
