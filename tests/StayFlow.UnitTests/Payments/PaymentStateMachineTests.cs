using StayFlow.Modules.Payments.Domain;
using StayFlow.SharedKernel.Common;

namespace StayFlow.UnitTests.Payments;

public sealed class PaymentStateMachineTests
{
    public static TheoryData<PaymentStatus, PaymentTrigger, PaymentStatus?> AllTransitions()
    {
        var data = new TheoryData<PaymentStatus, PaymentTrigger, PaymentStatus?>();

        var valid = new Dictionary<(PaymentStatus, PaymentTrigger), PaymentStatus>
        {
            [(PaymentStatus.Pending, PaymentTrigger.WebhookSucceeded)] = PaymentStatus.Held,
            [(PaymentStatus.Pending, PaymentTrigger.WebhookFailed)] = PaymentStatus.Failed,

            [(PaymentStatus.Held, PaymentTrigger.BookingCheckedIn)] = PaymentStatus.ReleaseScheduled,
            [(PaymentStatus.Held, PaymentTrigger.DisputeOpened)] = PaymentStatus.OnHold,
            [(PaymentStatus.Held, PaymentTrigger.PartialRefund)] = PaymentStatus.PartiallyRefunded,
            [(PaymentStatus.Held, PaymentTrigger.FullRefund)] = PaymentStatus.Refunded,

            [(PaymentStatus.ReleaseScheduled, PaymentTrigger.EscrowReleaseDue)] = PaymentStatus.Released,
            [(PaymentStatus.ReleaseScheduled, PaymentTrigger.DisputeOpened)] = PaymentStatus.OnHold,
            [(PaymentStatus.ReleaseScheduled, PaymentTrigger.PartialRefund)] = PaymentStatus.PartiallyRefunded,
            [(PaymentStatus.ReleaseScheduled, PaymentTrigger.FullRefund)] = PaymentStatus.Refunded,

            [(PaymentStatus.OnHold, PaymentTrigger.DisputeResolveRelease)] = PaymentStatus.Released,
            [(PaymentStatus.OnHold, PaymentTrigger.DisputeResolveFullRefund)] = PaymentStatus.Refunded,
            [(PaymentStatus.OnHold, PaymentTrigger.DisputeResolvePartialRefund)] = PaymentStatus.PartiallyRefunded,

            [(PaymentStatus.PartiallyRefunded, PaymentTrigger.EscrowReleaseDue)] = PaymentStatus.Released,
            [(PaymentStatus.PartiallyRefunded, PaymentTrigger.DisputeOpened)] = PaymentStatus.OnHold,
            [(PaymentStatus.PartiallyRefunded, PaymentTrigger.FullRefund)] = PaymentStatus.Refunded,
            [(PaymentStatus.PartiallyRefunded, PaymentTrigger.PayoutCompleted)] = PaymentStatus.PaidOut,

            [(PaymentStatus.Released, PaymentTrigger.PartialRefund)] = PaymentStatus.PartiallyRefunded,
            [(PaymentStatus.Released, PaymentTrigger.FullRefund)] = PaymentStatus.Refunded,
            [(PaymentStatus.Released, PaymentTrigger.PayoutCompleted)] = PaymentStatus.PaidOut
        };

        foreach (var status in Enum.GetValues<PaymentStatus>())
        {
            foreach (var trigger in Enum.GetValues<PaymentTrigger>())
            {
                var expected = valid.TryGetValue((status, trigger), out var target) ? target : (PaymentStatus?)null;
                data.Add(status, trigger, expected);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllTransitions))]
    public void Transition_table_matches_expected_result_for_every_state_and_trigger(
        PaymentStatus current,
        PaymentTrigger trigger,
        PaymentStatus? expected)
    {
        var result = PaymentStateMachine.Transition(current, trigger);

        if (expected.HasValue)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(expected.Value, result.Value);
        }
        else
        {
            Assert.False(result.IsSuccess);
            Assert.Equal(ErrorType.Conflict, result.Error!.Type);
            Assert.Equal("invalid_transition", result.Error.Code);
        }
    }
}
