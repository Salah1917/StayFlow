using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StayFlow.Modules.Payments.Contracts;
using StayFlow.Modules.Payments.Data;
using StayFlow.Modules.Payments.Domain;
using StayFlow.Modules.Payments.Handlers;
using StayFlow.Modules.Payments.Services;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Payments;

public sealed class PaymentsManagerTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Checkout_validates_ownership_extends_hold_and_reuses_PaymentIntent()
    {
        var bookingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();

        var bookingSeam = Substitute.For<IBookingPaymentSeam>();
        bookingSeam.GetForCheckoutAsync(bookingId, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<Guid>(1) == guestId
                ? Result<BookingCheckoutSnapshot>.Success(new BookingCheckoutSnapshot(
                    bookingId, Guid.NewGuid(), guestId, hostId, 11200, 10000, 0, 1200, 300, "USD", "pending_payment", BaseNow.AddMinutes(15)))
                : Result<BookingCheckoutSnapshot>.Failure(new Error("booking_owner_only", "Forbidden", ErrorType.Forbidden)));
        bookingSeam.ExtendHoldForCheckoutAsync(bookingId, guestId, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Result<DateTimeOffset>.Success(BaseNow.AddMinutes(20)));

        var gateway = new StubPaymentGateway();
        var (manager, _, _, _, _, _, _, _) = CreateManager(bookingSeam: bookingSeam, gateway: gateway);

        // Wrong guest -> 403
        var forbidden = await manager.CreateCheckoutAsync(Guid.NewGuid(), new CheckoutRequest(bookingId));
        Assert.False(forbidden.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, forbidden.Error!.Type);

        // First valid checkout creates PaymentIntent
        var first = await manager.CreateCheckoutAsync(guestId, new CheckoutRequest(bookingId));
        Assert.True(first.IsSuccess);
        Assert.Equal(11200L, first.Value.Amount);
        Assert.Equal(1, gateway.CreateCalls);

        // Second checkout reuses stored PaymentIntent without calling gateway again
        var second = await manager.CreateCheckoutAsync(guestId, new CheckoutRequest(bookingId));
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.PaymentIntentId, second.Value.PaymentIntentId);
        Assert.Equal(1, gateway.CreateCalls);
    }

    [Fact]
    public async Task Webhook_verifies_hmac_deduplicates_events_writes_ledger_and_enqueues_outbox()
    {
        // Verify Stripe HMAC-SHA256 signature helper
        var verifier = new StripeWebhookSignatureVerifier();
        const string secret = "whsec_test_secret";
        const string body = "{\"event_id\":\"evt_1\",\"type\":\"payment_intent.succeeded\"}";
        var validSig = ComputeStripeSig("1700000000", body, secret);

        Assert.True(verifier.Verify(body, validSig, secret));
        Assert.False(verifier.Verify(body, "t=1700000000,v1=deadbeef", secret));
        Assert.False(verifier.Verify(body, "", secret));

        // Process webhook -> held + ledger entries + outbox PaymentSucceeded
        var bookingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();

        var bookingSeam = Substitute.For<IBookingPaymentSeam>();
        bookingSeam.GetForCheckoutAsync(bookingId, guestId, Arg.Any<CancellationToken>())
            .Returns(Result<BookingCheckoutSnapshot>.Success(new BookingCheckoutSnapshot(
                bookingId, Guid.NewGuid(), guestId, hostId, 11200, 10000, 0, 1200, 300, "USD", "pending_payment", BaseNow.AddMinutes(15))));
        bookingSeam.ExtendHoldForCheckoutAsync(bookingId, guestId, Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Result<DateTimeOffset>.Success(BaseNow.AddMinutes(20)));

        var (manager, db, _, outboxStore, outboxScheduler, _, _, _) = CreateManager(bookingSeam: bookingSeam);
        var checkout = await manager.CreateCheckoutAsync(guestId, new CheckoutRequest(bookingId));

        var payload = $"{{\"event_id\":\"evt_pi_1\",\"type\":\"payment_intent.succeeded\",\"payment_intent_id\":\"{checkout.Value.PaymentIntentId}\"}}";
        var wh1 = await manager.ProcessWebhookAsync("evt_pi_1", "payment_intent.succeeded", payload);
        Assert.True(wh1.IsSuccess);
        Assert.True(wh1.Value.Processed);
        Assert.False(wh1.Value.Duplicate);

        var payment = await db.Payments.FirstAsync(p => p.Id == checkout.Value.PaymentId);
        Assert.Equal(PaymentStatus.Held, payment.Status);
        Assert.Equal(0L, db.LedgerEntries.Where(e => e.PaymentId == payment.Id).Sum(e => e.Amount));
        await outboxStore.Received(1).EnqueueAsync(Arg.Any<OutboxMessage>(), Arg.Any<CancellationToken>());
        outboxScheduler.Received(1).EnqueueProcessMessage(Arg.Any<Guid>());

        // Duplicate event_id returns 200 duplicate=true with no extra processing
        var whDup = await manager.ProcessWebhookAsync("evt_pi_1", "payment_intent.succeeded", payload);
        Assert.True(whDup.IsSuccess);
        Assert.False(whDup.Value.Processed);
        Assert.True(whDup.Value.Duplicate);
        await outboxStore.Received(1).EnqueueAsync(Arg.Any<OutboxMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Scheduled_escrow_release_moves_funds_and_duplicate_release_never_double_credits()
    {
        var (manager, db, publisher, _, _, _, _, clock) = CreateManager();
        var bookingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();

        var payment = Payment.CreatePending(bookingId, guestId, hostId, 11200, 9700, 1500, "USD", BaseNow).Value;
        payment.ApplyTransition(PaymentTrigger.WebhookSucceeded, BaseNow);
        db.Payments.Add(payment);
        db.LedgerEntries.AddRange(EscrowLedgerFactory.BuildCaptureEntries(payment, "evt_cap", BaseNow));
        await db.SaveChangesAsync();

        // Check-in schedules release 24h later
        var checkInAt = BaseNow.AddHours(2);
        await new BookingCheckedInHandler(manager).Handle(
            new BookingCheckedIn(bookingId, Guid.NewGuid(), guestId, hostId, checkInAt),
            CancellationToken.None);

        var reloaded = await db.Payments.FindAsync(payment.Id);
        Assert.Equal(PaymentStatus.ReleaseScheduled, reloaded!.Status);
        Assert.Equal(checkInAt.AddHours(24), reloaded.ReleaseAt);

        // Before 24h -> 0 released
        clock.UtcNow.Returns(checkInAt.AddHours(23));
        Assert.Equal(0, await manager.ReleaseDueEscrowsAsync());

        // Past 24h -> releases once
        clock.UtcNow.Returns(checkInAt.AddHours(25));
        Assert.Equal(1, await manager.ReleaseDueEscrowsAsync());
        var afterFirstRelease = await db.Payments.AsNoTracking().FirstAsync(p => p.Id == payment.Id);
        Assert.Equal(PaymentStatus.Released, afterFirstRelease.Status);

        // Duplicate release run -> 0 released, host balance remains exactly 9700 (never double-credited!)
        Assert.Equal(0, await manager.ReleaseDueEscrowsAsync());

        var earnings = await manager.GetHostEarningsAsync(hostId, null, null);
        Assert.Equal(0L, earnings.Value.Pending);
        Assert.Equal(9700L, earnings.Value.Available);
        await publisher.Received(1).Publish(
            Arg.Is<EscrowReleased>(e => e.PaymentId == payment.Id && e.HostPayoutAmount == 9700L),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Disputes_enforce_24h_window_put_payment_on_hold_and_resolve_with_partial_refund()
    {
        var bookingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var checkInUtc = BaseNow;

        var bookingSeam = Substitute.For<IBookingPaymentSeam>();
        bookingSeam.GetCheckInWindowAsync(bookingId, guestId, Arg.Any<CancellationToken>())
            .Returns(Result<BookingCheckInWindowInfo>.Success(new BookingCheckInWindowInfo(
                bookingId, Guid.NewGuid(), guestId, hostId, "in_stay", checkInUtc)));

        var (manager, db, publisher, _, _, _, _, clock) = CreateManager(bookingSeam: bookingSeam);

        var payment = Payment.CreatePending(bookingId, guestId, hostId, 11200, 9700, 1500, "USD", BaseNow.AddDays(-1)).Value;
        payment.ApplyTransition(PaymentTrigger.WebhookSucceeded, BaseNow.AddDays(-1));
        payment.ApplyTransition(PaymentTrigger.BookingCheckedIn, BaseNow, releaseAt: checkInUtc.AddHours(24));
        db.Payments.Add(payment);
        db.LedgerEntries.AddRange(EscrowLedgerFactory.BuildCaptureEntries(payment, "evt_disp_cap", BaseNow.AddDays(-1)));
        await db.SaveChangesAsync();

        // Outside 24h window -> 422
        clock.UtcNow.Returns(checkInUtc.AddHours(25));
        var tooLate = await manager.ReportIssueAsync(bookingId, guestId, new ReportIssueRequest("Late report", null));
        Assert.False(tooLate.IsSuccess);
        Assert.Equal(ErrorType.Validation, tooLate.Error!.Type);

        // Within 24h window -> succeeds and moves payment to on_hold (release job skips it)
        clock.UtcNow.Returns(checkInUtc.AddHours(3));
        var opened = await manager.ReportIssueAsync(bookingId, guestId, new ReportIssueRequest("No hot water", ["https://cdn/1.jpg"]));
        Assert.True(opened.IsSuccess);
        Assert.Equal(PaymentStatus.OnHold, (await db.Payments.FindAsync(payment.Id))!.Status);
        await publisher.Received(1).Publish(Arg.Any<DisputeOpened>(), Arg.Any<CancellationToken>());

        // Release job skips disputed on_hold payment
        clock.UtcNow.Returns(checkInUtc.AddHours(30));
        Assert.Equal(0, await manager.ReleaseDueEscrowsAsync());

        // Admin resolves with partial refund of 3000
        var adminId = Guid.NewGuid();
        var resolved = await manager.ResolveDisputeAsync(
            opened.Value.Id,
            adminId,
            new ResolveDisputeRequest("refund_partial", 3000, "Partial refund for broken heater"));
        Assert.True(resolved.IsSuccess);
        Assert.Equal("resolved", resolved.Value.Status);
        Assert.Equal(3000L, resolved.Value.RefundAmount);

        var finalPayment = await db.Payments.FindAsync(payment.Id);
        Assert.Equal(PaymentStatus.PartiallyRefunded, finalPayment!.Status);
        Assert.Equal(0L, db.LedgerEntries.Where(e => e.PaymentId == payment.Id).Sum(e => e.Amount));
        await publisher.Received(1).Publish(Arg.Is<DisputeResolved>(r => r.RefundAmount == 3000L), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Weekly_payouts_skip_missing_method_handle_failures_and_pay_available_hosts()
    {
        var payoutMethodReader = Substitute.For<IHostPayoutMethodReader>();
        var payoutProvider = Substitute.For<IPayoutProvider>();
        var (manager, db, publisher, _, _, _, _, clock) = CreateManager(
            payoutMethodReader: payoutMethodReader,
            payoutProvider: payoutProvider);

        var hostWithMethod = Guid.NewGuid();
        var hostWithoutMethod = Guid.NewGuid();

        // Seed 1 released payment for each host
        foreach (var h in new[] { hostWithMethod, hostWithoutMethod })
        {
            var p = Payment.CreatePending(Guid.NewGuid(), Guid.NewGuid(), h, 11200, 9700, 1500, "USD", BaseNow).Value;
            p.ApplyTransition(PaymentTrigger.WebhookSucceeded, BaseNow);
            p.ApplyTransition(PaymentTrigger.BookingCheckedIn, BaseNow, BaseNow.AddHours(24));
            p.ApplyTransition(PaymentTrigger.EscrowReleaseDue, BaseNow.AddHours(25));
            db.Payments.Add(p);
            db.LedgerEntries.AddRange(EscrowLedgerFactory.BuildCaptureEntries(p, $"cap_{h:N}", BaseNow));
            db.LedgerEntries.AddRange(EscrowLedgerFactory.BuildReleaseEntries(p.Id, p.BookingId, h, 9700, "USD", $"rel_{h:N}", BaseNow.AddHours(25)));
        }
        await db.SaveChangesAsync();

        payoutMethodReader.GetPayoutMethodTokenAsync(hostWithMethod, Arg.Any<CancellationToken>()).Returns("tok_host_1");
        payoutMethodReader.GetPayoutMethodTokenAsync(hostWithoutMethod, Arg.Any<CancellationToken>()).Returns((string?)null);

        // First run: provider fails for hostWithMethod -> keeps funds available
        payoutProvider.PayoutAsync(Arg.Any<PayoutRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PayoutResult(false, null, "bank_timeout"));

        Assert.Equal(0, await manager.RunWeeklyPayoutsAsync());
        Assert.Equal(9700L, (await manager.GetHostEarningsAsync(hostWithMethod, null, null)).Value.Available);
        Assert.Equal(9700L, (await manager.GetHostEarningsAsync(hostWithoutMethod, null, null)).Value.Available);

        // Second run: provider succeeds -> hostWithMethod becomes paid_out; hostWithoutMethod stays available
        clock.UtcNow.Returns(BaseNow.AddDays(7));
        payoutProvider.PayoutAsync(Arg.Any<PayoutRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PayoutResult(true, "tr_success_1", null));

        Assert.Equal(1, await manager.RunWeeklyPayoutsAsync());
        var paidEarnings = await manager.GetHostEarningsAsync(hostWithMethod, null, null);
        Assert.Equal(0L, paidEarnings.Value.Available);
        Assert.Equal(9700L, paidEarnings.Value.PaidOut);
        Assert.Equal(9700L, (await manager.GetHostEarningsAsync(hostWithoutMethod, null, null)).Value.Available);
        await publisher.Received(1).Publish(
            Arg.Is<PayoutCompleted>(p => p.HostId == hostWithMethod && p.Amount == 9700L),
            Arg.Any<CancellationToken>());
    }

    private static (
        PaymentsManager Manager,
        PaymentsDbContext Db,
        IPublisher Publisher,
        IOutboxStore OutboxStore,
        IOutboxJobScheduler OutboxScheduler,
        StubPaymentGateway Gateway,
        StubRefundProcessor RefundProcessor,
        IClock Clock)
        CreateManager(
            IBookingPaymentSeam? bookingSeam = null,
            StubPaymentGateway? gateway = null,
            IHostPayoutMethodReader? payoutMethodReader = null,
            IPayoutProvider? payoutProvider = null)
    {
        var dbOptions = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseInMemoryDatabase($"PaymentsUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new PaymentsDbContext(dbOptions);

        var repo = new PaymentsRepository(db);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var gw = gateway ?? new StubPaymentGateway();
        var rp = new StubRefundProcessor();
        var outboxStore = Substitute.For<IOutboxStore>();
        var outboxScheduler = Substitute.For<IOutboxJobScheduler>();
        var publisher = Substitute.For<IPublisher>();

        var manager = new PaymentsManager(
            repo,
            bookingSeam ?? new DefaultBookingPaymentSeamStub(),
            gw,
            rp,
            new DbWebhookEventStore(db),
            payoutMethodReader ?? new DefaultHostPayoutMethodReaderStub(),
            payoutProvider ?? new DefaultPayoutProviderStub(),
            outboxStore,
            new SystemTextOutboxEventSerializer(),
            outboxScheduler,
            new NullEscrowMetrics(),
            new CorrelationContext(),
            publisher,
            clock,
            Options.Create(new PaymentsOptions()),
            NullLogger<PaymentsManager>.Instance);

        return (manager, db, publisher, outboxStore, outboxScheduler, gw, rp, clock);
    }

    private static string ComputeStripeSig(string timestamp, string payload, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hex = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}"))).ToLowerInvariant();
        return $"t={timestamp},v1={hex}";
    }
}
