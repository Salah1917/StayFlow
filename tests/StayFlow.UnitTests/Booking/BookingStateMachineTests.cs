using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Common;

namespace StayFlow.UnitTests.Booking;

public sealed class BookingStateMachineTests
{
    public static TheoryData<BookingStatus, BookingTrigger, BookingStatus?> AllTransitions()
    {
        var data = new TheoryData<BookingStatus, BookingTrigger, BookingStatus?>();

        var valid = new Dictionary<(BookingStatus, BookingTrigger), BookingStatus>
        {
            [(BookingStatus.Requested, BookingTrigger.HostAccept)] = BookingStatus.PendingPayment,
            [(BookingStatus.Requested, BookingTrigger.HostDecline)] = BookingStatus.Declined,
            [(BookingStatus.Requested, BookingTrigger.HoldExpired)] = BookingStatus.Expired,

            [(BookingStatus.PendingPayment, BookingTrigger.PaymentSucceeded)] = BookingStatus.Confirmed,
            [(BookingStatus.PendingPayment, BookingTrigger.HoldExpired)] = BookingStatus.Expired,
            [(BookingStatus.PendingPayment, BookingTrigger.GuestCancel)] = BookingStatus.CancelledByGuest,

            [(BookingStatus.Confirmed, BookingTrigger.GuestCancel)] = BookingStatus.CancelledByGuest,
            [(BookingStatus.Confirmed, BookingTrigger.HostCancel)] = BookingStatus.CancelledByHost,
            [(BookingStatus.Confirmed, BookingTrigger.CheckInReached)] = BookingStatus.InStay,

            [(BookingStatus.InStay, BookingTrigger.CheckOutReached)] = BookingStatus.Completed
        };

        foreach (var status in Enum.GetValues<BookingStatus>())
        {
            foreach (var trigger in Enum.GetValues<BookingTrigger>())
            {
                var expected = valid.TryGetValue((status, trigger), out var target) ? target : (BookingStatus?)null;
                data.Add(status, trigger, expected);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllTransitions))]
    public void Transition_table_matches_expected_result_for_every_state_and_trigger(
        BookingStatus current,
        BookingTrigger trigger,
        BookingStatus? expected)
    {
        var result = BookingStateMachine.Transition(current, trigger);

        if (expected.HasValue)
        {
            Assert.True(result.IsSuccess, $"Expected {current} + {trigger} -> {expected}, got failure: {result.Error?.Code}");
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
