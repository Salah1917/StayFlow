using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Payments.Domain;

public enum PaymentStatus
{
    Pending,
    Held,
    ReleaseScheduled,
    Released,
    PaidOut,
    OnHold,
    PartiallyRefunded,
    Refunded,
    Failed
}

public enum PaymentTrigger
{
    WebhookSucceeded,
    WebhookFailed,
    BookingCheckedIn,
    EscrowReleaseDue,
    DisputeOpened,
    DisputeResolveRelease,
    DisputeResolveFullRefund,
    DisputeResolvePartialRefund,
    PartialRefund,
    FullRefund,
    PayoutCompleted
}

public static class PaymentStateMachine
{
    public static bool IsTerminal(PaymentStatus status) =>
        status is PaymentStatus.PaidOut
            or PaymentStatus.Refunded
            or PaymentStatus.Failed;

    public static Result<PaymentStatus> Transition(PaymentStatus current, PaymentTrigger trigger)
    {
        if (IsTerminal(current))
        {
            return Result<PaymentStatus>.Failure(new Error(
                "invalid_transition",
                $"Payment is in terminal state '{ToSnakeCase(current)}' and cannot handle '{trigger}'.",
                ErrorType.Conflict));
        }

        PaymentStatus? next = (current, trigger) switch
        {
            (PaymentStatus.Pending, PaymentTrigger.WebhookSucceeded) => PaymentStatus.Held,
            (PaymentStatus.Pending, PaymentTrigger.WebhookFailed) => PaymentStatus.Failed,

            (PaymentStatus.Held, PaymentTrigger.BookingCheckedIn) => PaymentStatus.ReleaseScheduled,
            (PaymentStatus.Held, PaymentTrigger.DisputeOpened) => PaymentStatus.OnHold,
            (PaymentStatus.Held, PaymentTrigger.PartialRefund) => PaymentStatus.PartiallyRefunded,
            (PaymentStatus.Held, PaymentTrigger.FullRefund) => PaymentStatus.Refunded,

            (PaymentStatus.ReleaseScheduled, PaymentTrigger.EscrowReleaseDue) => PaymentStatus.Released,
            (PaymentStatus.ReleaseScheduled, PaymentTrigger.DisputeOpened) => PaymentStatus.OnHold,
            (PaymentStatus.ReleaseScheduled, PaymentTrigger.PartialRefund) => PaymentStatus.PartiallyRefunded,
            (PaymentStatus.ReleaseScheduled, PaymentTrigger.FullRefund) => PaymentStatus.Refunded,

            (PaymentStatus.OnHold, PaymentTrigger.DisputeResolveRelease) => PaymentStatus.Released,
            (PaymentStatus.OnHold, PaymentTrigger.DisputeResolveFullRefund) => PaymentStatus.Refunded,
            (PaymentStatus.OnHold, PaymentTrigger.DisputeResolvePartialRefund) => PaymentStatus.PartiallyRefunded,

            (PaymentStatus.PartiallyRefunded, PaymentTrigger.EscrowReleaseDue) => PaymentStatus.Released,
            (PaymentStatus.PartiallyRefunded, PaymentTrigger.DisputeOpened) => PaymentStatus.OnHold,
            (PaymentStatus.PartiallyRefunded, PaymentTrigger.FullRefund) => PaymentStatus.Refunded,
            (PaymentStatus.PartiallyRefunded, PaymentTrigger.PayoutCompleted) => PaymentStatus.PaidOut,

            (PaymentStatus.Released, PaymentTrigger.PartialRefund) => PaymentStatus.PartiallyRefunded,
            (PaymentStatus.Released, PaymentTrigger.FullRefund) => PaymentStatus.Refunded,
            (PaymentStatus.Released, PaymentTrigger.PayoutCompleted) => PaymentStatus.PaidOut,

            _ => null
        };

        return next.HasValue
            ? Result<PaymentStatus>.Success(next.Value)
            : Result<PaymentStatus>.Failure(new Error(
                "invalid_transition",
                $"Cannot transition payment from '{ToSnakeCase(current)}' on '{trigger}'.",
                ErrorType.Conflict));
    }

    public static string ToSnakeCase(PaymentStatus status) => status switch
    {
        PaymentStatus.Pending => "pending",
        PaymentStatus.Held => "held",
        PaymentStatus.ReleaseScheduled => "release_scheduled",
        PaymentStatus.Released => "released",
        PaymentStatus.PaidOut => "paid_out",
        PaymentStatus.OnHold => "on_hold",
        PaymentStatus.PartiallyRefunded => "partially_refunded",
        PaymentStatus.Refunded => "refunded",
        PaymentStatus.Failed => "failed",
        _ => "unknown"
    };
}
