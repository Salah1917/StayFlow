using StayFlow.Modules.Payments.Domain;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.UnitTests.Payments;

public sealed class EscrowLedgerPropertyTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Property_every_payment_ledger_sums_to_zero_at_every_step_across_random_scenarios()
    {
        var rng = new Random(20261226);

        for (var trial = 0; trial < 300; trial++)
        {
            var accommodationAndCleaning = rng.Next(1_000, 500_000);
            var guestFeePct = rng.Next(5, 18);
            var hostFeePct = rng.Next(1, 8);

            var guestFee = Money.Of(accommodationAndCleaning, "USD").Percentage(guestFeePct).Amount;
            var hostFee = Money.Of(accommodationAndCleaning, "USD").Percentage(hostFeePct).Amount;
            var gross = accommodationAndCleaning + guestFee;
            var hostShare = accommodationAndCleaning - hostFee;
            var platformFee = guestFee + hostFee;

            var payment = Payment.CreatePending(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                gross,
                hostShare,
                platformFee,
                "USD",
                BaseNow).Value;

            var ledger = new List<EscrowLedgerEntry>();

            // Step 1: Capture
            ledger.AddRange(EscrowLedgerFactory.BuildCaptureEntries(payment, $"evt_cap_{trial}", BaseNow));
            AssertZeroSum(ledger, trial, "capture");

            var scenario = trial % 4;
            if (scenario == 0)
            {
                // Full release -> full payout
                var pending = PendingHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildReleaseEntries(
                    payment.Id, payment.BookingId, payment.HostId, pending, "USD", $"rel_{trial}", BaseNow.AddDays(1)));
                AssertZeroSum(ledger, trial, "release");

                var avail = AvailableHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildPayoutEntries(
                    payment.Id, payment.BookingId, payment.HostId, avail, "USD", $"po_{trial}", BaseNow.AddDays(7)));
                AssertZeroSum(ledger, trial, "payout");
                Assert.Equal(0L, PendingHostBalance(ledger));
                Assert.Equal(0L, AvailableHostBalance(ledger));
            }
            else if (scenario == 1)
            {
                // Full refund (100% including fees) -> charge.refunded disbursement
                ledger.AddRange(EscrowLedgerFactory.BuildRefundAllocationEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    gross, PendingHostBalance(ledger), AvailableHostBalance(ledger),
                    "USD", $"ref_alloc_{trial}", BaseNow.AddHours(2)));
                AssertZeroSum(ledger, trial, "full-refund-alloc");

                ledger.AddRange(EscrowLedgerFactory.BuildRefundDisbursementEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    gross, "USD", $"ref_disb_{trial}", BaseNow.AddHours(3)));
                AssertZeroSum(ledger, trial, "full-refund-disb");

                Assert.Equal(0L, ledger.Sum(e => e.Amount));
                Assert.Equal(0L, GuestFundsBalance(ledger));
                Assert.Equal(0L, PendingHostBalance(ledger));
            }
            else if (scenario == 2)
            {
                // Partial refund before release -> release remaining -> payout remaining
                var partialRefund = rng.Next(100, (int)Math.Max(101, hostShare));
                ledger.AddRange(EscrowLedgerFactory.BuildRefundAllocationEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    partialRefund, PendingHostBalance(ledger), AvailableHostBalance(ledger),
                    "USD", $"pref_alloc_{trial}", BaseNow.AddHours(4)));
                AssertZeroSum(ledger, trial, "partial-refund-alloc");

                ledger.AddRange(EscrowLedgerFactory.BuildRefundDisbursementEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    partialRefund, "USD", $"pref_disb_{trial}", BaseNow.AddHours(5)));
                AssertZeroSum(ledger, trial, "partial-refund-disb");

                var remainingPending = PendingHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildReleaseEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    remainingPending, "USD", $"rel_{trial}", BaseNow.AddDays(1)));
                AssertZeroSum(ledger, trial, "partial-release");

                var avail = AvailableHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildPayoutEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    avail, "USD", $"po_{trial}", BaseNow.AddDays(7)));
                AssertZeroSum(ledger, trial, "partial-payout");
                Assert.Equal(0L, PendingHostBalance(ledger));
                Assert.Equal(0L, AvailableHostBalance(ledger));
            }
            else
            {
                // Multiple partial refunds across before & after release
                var firstRefund = rng.Next(50, (int)Math.Max(51, hostShare / 2));
                ledger.AddRange(EscrowLedgerFactory.BuildRefundAllocationEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    firstRefund, PendingHostBalance(ledger), AvailableHostBalance(ledger),
                    "USD", $"mref1_alloc_{trial}", BaseNow.AddHours(1)));
                AssertZeroSum(ledger, trial, "multi-ref1-alloc");

                var remainingPending = PendingHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildReleaseEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    remainingPending, "USD", $"mrel_{trial}", BaseNow.AddDays(1)));
                AssertZeroSum(ledger, trial, "multi-release");

                var secondRefund = rng.Next(1, (int)Math.Max(2, AvailableHostBalance(ledger)));
                ledger.AddRange(EscrowLedgerFactory.BuildRefundAllocationEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    secondRefund, PendingHostBalance(ledger), AvailableHostBalance(ledger),
                    "USD", $"mref2_alloc_{trial}", BaseNow.AddDays(2)));
                AssertZeroSum(ledger, trial, "multi-ref2-alloc");

                ledger.AddRange(EscrowLedgerFactory.BuildRefundDisbursementEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    firstRefund + secondRefund, "USD", $"mref_disb_{trial}", BaseNow.AddDays(2)));
                AssertZeroSum(ledger, trial, "multi-ref-disb");

                var finalAvail = AvailableHostBalance(ledger);
                ledger.AddRange(EscrowLedgerFactory.BuildPayoutEntries(
                    payment.Id, payment.BookingId, payment.HostId,
                    finalAvail, "USD", $"mpo_{trial}", BaseNow.AddDays(7)));
                AssertZeroSum(ledger, trial, "multi-payout");
            }
        }
    }

    private static void AssertZeroSum(IReadOnlyList<EscrowLedgerEntry> ledger, int trial, string step)
    {
        var sum = ledger.Sum(e => e.Amount);
        Assert.True(sum == 0L, $"Trial {trial} step '{step}' failed zero-sum invariant: sum={sum}");
    }

    private static long PendingHostBalance(IReadOnlyList<EscrowLedgerEntry> ledger) =>
        -ledger.Where(e => e.Account == LedgerAccount.HostPayablePending).Sum(e => e.Amount);

    private static long AvailableHostBalance(IReadOnlyList<EscrowLedgerEntry> ledger) =>
        -ledger.Where(e => e.Account == LedgerAccount.HostPayableAvailable).Sum(e => e.Amount);

    private static long GuestFundsBalance(IReadOnlyList<EscrowLedgerEntry> ledger) =>
        ledger.Where(e => e.Account == LedgerAccount.GuestFundsHeld).Sum(e => e.Amount);
}
