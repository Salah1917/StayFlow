using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Payments.Domain;

public enum LedgerAccount
{
    GuestFundsHeld,
    HostPayablePending,
    HostPayableAvailable,
    PlatformRevenue,
    RefundsPayable
}

public enum LedgerEntryType
{
    EscrowCaptureGuestFunds,
    EscrowAllocateHostPending,
    EscrowAllocatePlatformFee,
    EscrowReleasePendingDebit,
    EscrowReleaseAvailableCredit,
    RefundHostReversal,
    RefundPlatformReversal,
    RefundPayableCredit,
    RefundDisbursedPayableDebit,
    RefundDisbursedGuestFundsCredit,
    PayoutHostAvailableDebit,
    PayoutGuestFundsCredit
}

/// <summary>
/// Immutable, append-only double-entry escrow ledger row.
/// Never updated or deleted; corrections are new reversing entries.
/// Unique index on <c>(PaymentId, EntryType, SourceEventId)</c> prevents duplicate processing.
/// </summary>
public sealed class EscrowLedgerEntry : Entity<Guid>
{
    private EscrowLedgerEntry()
    {
        SourceEventId = string.Empty;
        Currency = Money.DefaultCurrency;
        Description = string.Empty;
    }

    private EscrowLedgerEntry(
        Guid id,
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        LedgerAccount account,
        LedgerEntryType entryType,
        string sourceEventId,
        long amount,
        string currency,
        string description,
        DateTimeOffset createdAt)
        : base(id)
    {
        PaymentId = paymentId;
        BookingId = bookingId;
        HostId = hostId;
        Account = account;
        EntryType = entryType;
        SourceEventId = sourceEventId;
        Amount = amount;
        Currency = currency;
        Description = description;
        CreatedAt = createdAt;
    }

    public Guid PaymentId { get; private set; }
    public Guid BookingId { get; private set; }
    public Guid HostId { get; private set; }
    public LedgerAccount Account { get; private set; }
    public LedgerEntryType EntryType { get; private set; }
    public string SourceEventId { get; private set; }
    public long Amount { get; private set; }
    public string Currency { get; private set; }
    public string Description { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static EscrowLedgerEntry Create(
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        LedgerAccount account,
        LedgerEntryType entryType,
        string sourceEventId,
        long amount,
        string currency,
        string description,
        DateTimeOffset now)
    {
        if (paymentId == Guid.Empty || bookingId == Guid.Empty || hostId == Guid.Empty)
        {
            throw new DomainException("Payment, booking, and host IDs are required on ledger entries.");
        }
        if (string.IsNullOrWhiteSpace(sourceEventId))
        {
            throw new DomainException("source_event_id is required on ledger entries.");
        }

        return new EscrowLedgerEntry(
            Guid.NewGuid(),
            paymentId,
            bookingId,
            hostId,
            account,
            entryType,
            sourceEventId.Trim(),
            amount,
            Money.Of(Math.Abs(amount), currency).Currency,
            description,
            now);
    }
}

/// <summary>
/// Pure double-entry generator guaranteeing every produced batch sums to zero across accounts.
/// </summary>
public static class EscrowLedgerFactory
{
    public static IReadOnlyList<EscrowLedgerEntry> BuildCaptureEntries(
        Payment payment,
        string sourceEventId,
        DateTimeOffset now)
    {
        var entries = new List<EscrowLedgerEntry>(3)
        {
            EscrowLedgerEntry.Create(
                payment.Id, payment.BookingId, payment.HostId,
                LedgerAccount.GuestFundsHeld, LedgerEntryType.EscrowCaptureGuestFunds,
                sourceEventId, +payment.GrossAmount, payment.Currency,
                "Guest funds captured into escrow", now)
        };

        if (payment.HostShareAmount != 0)
        {
            entries.Add(EscrowLedgerEntry.Create(
                payment.Id, payment.BookingId, payment.HostId,
                LedgerAccount.HostPayablePending, LedgerEntryType.EscrowAllocateHostPending,
                sourceEventId, -payment.HostShareAmount, payment.Currency,
                "Allocate pending host payout", now));
        }

        if (payment.PlatformFeeAmount != 0)
        {
            entries.Add(EscrowLedgerEntry.Create(
                payment.Id, payment.BookingId, payment.HostId,
                LedgerAccount.PlatformRevenue, LedgerEntryType.EscrowAllocatePlatformFee,
                sourceEventId, -payment.PlatformFeeAmount, payment.Currency,
                "Allocate platform service fees", now));
        }

        return entries;
    }

    public static IReadOnlyList<EscrowLedgerEntry> BuildReleaseEntries(
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        long releasableHostShare,
        string currency,
        string sourceEventId,
        DateTimeOffset now)
    {
        if (releasableHostShare <= 0)
        {
            return [];
        }

        return
        [
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.HostPayablePending, LedgerEntryType.EscrowReleasePendingDebit,
                sourceEventId, +releasableHostShare, currency,
                "Release host funds from pending escrow", now),
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.HostPayableAvailable, LedgerEntryType.EscrowReleaseAvailableCredit,
                sourceEventId, -releasableHostShare, currency,
                "Host funds available for payout", now)
        ];
    }

    public static IReadOnlyList<EscrowLedgerEntry> BuildRefundAllocationEntries(
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        long refundAmount,
        long remainingHostPending,
        long remainingHostAvailable,
        string currency,
        string sourceEventId,
        DateTimeOffset now)
    {
        if (refundAmount <= 0)
        {
            return [];
        }

        var entries = new List<EscrowLedgerEntry>(4);
        var remainingToAllocate = refundAmount;

        var pendingReversal = Math.Min(remainingToAllocate, Math.Max(0, remainingHostPending));
        if (pendingReversal > 0)
        {
            entries.Add(EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.HostPayablePending, LedgerEntryType.RefundHostReversal,
                sourceEventId, +pendingReversal, currency,
                "Reverse pending host payable for refund", now));
            remainingToAllocate -= pendingReversal;
        }

        var availableReversal = Math.Min(remainingToAllocate, Math.Max(0, remainingHostAvailable));
        if (availableReversal > 0)
        {
            entries.Add(EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.HostPayableAvailable, LedgerEntryType.RefundHostReversal,
                sourceEventId, +availableReversal, currency,
                "Reverse available host payable for refund", now));
            remainingToAllocate -= availableReversal;
        }

        if (remainingToAllocate > 0)
        {
            entries.Add(EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.PlatformRevenue, LedgerEntryType.RefundPlatformReversal,
                sourceEventId, +remainingToAllocate, currency,
                "Reverse platform revenue for refund", now));
        }

        entries.Add(EscrowLedgerEntry.Create(
            paymentId, bookingId, hostId,
            LedgerAccount.RefundsPayable, LedgerEntryType.RefundPayableCredit,
            sourceEventId, -refundAmount, currency,
            "Allocate refund payable to guest", now));

        return entries;
    }

    public static IReadOnlyList<EscrowLedgerEntry> BuildRefundDisbursementEntries(
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        long refundAmount,
        string currency,
        string sourceEventId,
        DateTimeOffset now)
    {
        if (refundAmount <= 0)
        {
            return [];
        }

        return
        [
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.RefundsPayable, LedgerEntryType.RefundDisbursedPayableDebit,
                sourceEventId, +refundAmount, currency,
                "Clear refund payable on Stripe confirmation", now),
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.GuestFundsHeld, LedgerEntryType.RefundDisbursedGuestFundsCredit,
                sourceEventId, -refundAmount, currency,
                "Disburse refunded funds from escrow", now)
        ];
    }

    public static IReadOnlyList<EscrowLedgerEntry> BuildPayoutEntries(
        Guid paymentId,
        Guid bookingId,
        Guid hostId,
        long payoutAmount,
        string currency,
        string sourceEventId,
        DateTimeOffset now)
    {
        if (payoutAmount <= 0)
        {
            return [];
        }

        return
        [
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.HostPayableAvailable, LedgerEntryType.PayoutHostAvailableDebit,
                sourceEventId, +payoutAmount, currency,
                "Clear available host payable on payout", now),
            EscrowLedgerEntry.Create(
                paymentId, bookingId, hostId,
                LedgerAccount.GuestFundsHeld, LedgerEntryType.PayoutGuestFundsCredit,
                sourceEventId, -payoutAmount, currency,
                "Disburse host payout from escrow", now)
        ];
    }
}
