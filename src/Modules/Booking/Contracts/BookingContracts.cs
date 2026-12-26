using System.Text.Json.Serialization;

namespace StayFlow.Modules.Booking.Contracts;

public sealed class BookingFeeOptions
{
    public const string SectionName = "BookingFees";

    public decimal GuestServiceFeePercent { get; set; } = 12m;

    public decimal HostServiceFeePercent { get; set; } = 3m;
}

public sealed record GuestCountsDto(
    [property: JsonPropertyName("adults")] int Adults,
    [property: JsonPropertyName("children")] int Children,
    [property: JsonPropertyName("infants")] int Infants);

public sealed record BookingQuoteRequest(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("guests")] GuestCountsDto Guests);

public sealed record QuoteNightDto(
    [property: JsonPropertyName("date")] DateOnly Date,
    [property: JsonPropertyName("price")] long Price);

public sealed record BookingQuoteResponse(
    [property: JsonPropertyName("available")] bool Available,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("nights")] IReadOnlyList<QuoteNightDto>? Nights,
    [property: JsonPropertyName("accommodation_subtotal")] long? AccommodationSubtotal,
    [property: JsonPropertyName("discount")] long? Discount,
    [property: JsonPropertyName("cleaning_fee")] long? CleaningFee,
    [property: JsonPropertyName("guest_service_fee")] long? GuestServiceFee,
    [property: JsonPropertyName("total")] long? Total,
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("cancellation_policy")] string? CancellationPolicy,
    [property: JsonPropertyName("refund_preview")] string? RefundPreview);

public sealed record CreateBookingRequest(
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("guests")] GuestCountsDto Guests,
    [property: JsonPropertyName("message_to_host")] string? MessageToHost);

public sealed record CancelBookingRequest(
    [property: JsonPropertyName("reason")] string? Reason);

public sealed record BookingStatusHistoryDto(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] string To,
    [property: JsonPropertyName("reason")] string? Reason,
    [property: JsonPropertyName("actor")] string Actor,
    [property: JsonPropertyName("timestamp")] DateTimeOffset Timestamp);

public sealed record BookingResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("guest_id")] Guid GuestId,
    [property: JsonPropertyName("host_id")] Guid HostId,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("guests")] GuestCountsDto Guests,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("confirmation_code")] string ConfirmationCode,
    [property: JsonPropertyName("accommodation_subtotal")] long AccommodationSubtotal,
    [property: JsonPropertyName("discount")] long Discount,
    [property: JsonPropertyName("cleaning_fee")] long CleaningFee,
    [property: JsonPropertyName("guest_service_fee")] long GuestServiceFee,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("cancellation_policy")] string CancellationPolicy,
    [property: JsonPropertyName("hold_expires_at")] DateTimeOffset? HoldExpiresAt,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record BookingDetailsResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("guest_id")] Guid GuestId,
    [property: JsonPropertyName("host_id")] Guid HostId,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("guests")] GuestCountsDto Guests,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("confirmation_code")] string ConfirmationCode,
    [property: JsonPropertyName("nights")] IReadOnlyList<QuoteNightDto> Nights,
    [property: JsonPropertyName("accommodation_subtotal")] long AccommodationSubtotal,
    [property: JsonPropertyName("discount")] long Discount,
    [property: JsonPropertyName("cleaning_fee")] long CleaningFee,
    [property: JsonPropertyName("guest_service_fee")] long GuestServiceFee,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("cancellation_policy")] string CancellationPolicy,
    [property: JsonPropertyName("cancellation_policy_text")] string CancellationPolicyText,
    [property: JsonPropertyName("hold_expires_at")] DateTimeOffset? HoldExpiresAt,
    [property: JsonPropertyName("refund_amount")] long? RefundAmount,
    [property: JsonPropertyName("status_history")] IReadOnlyList<BookingStatusHistoryDto> StatusHistory,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record TripSummaryResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("listing_title")] string ListingTitle,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("confirmation_code")] string ConfirmationCode,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("hold_expires_at")] DateTimeOffset? HoldExpiresAt);

public sealed record HostReservationSummaryResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("guest_id")] Guid GuestId,
    [property: JsonPropertyName("guest_first_name")] string GuestFirstName,
    [property: JsonPropertyName("check_in")] DateOnly CheckIn,
    [property: JsonPropertyName("check_out")] DateOnly CheckOut,
    [property: JsonPropertyName("guests")] GuestCountsDto Guests,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("confirmation_code")] string ConfirmationCode,
    [property: JsonPropertyName("payout_estimate")] long PayoutEstimate,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("hold_expires_at")] DateTimeOffset? HoldExpiresAt);

public sealed record CancellationPreviewResponse(
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("refund_amount")] long RefundAmount,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("guest_service_fee_refunded")] bool GuestServiceFeeRefunded,
    [property: JsonPropertyName("refund_percentage")] int RefundPercentage,
    [property: JsonPropertyName("policy")] string Policy,
    [property: JsonPropertyName("explanation")] string Explanation);

public sealed record ListingAccessResponse(
    [property: JsonPropertyName("booking_id")] Guid BookingId,
    [property: JsonPropertyName("listing_id")] Guid ListingId,
    [property: JsonPropertyName("listing_title")] string ListingTitle,
    [property: JsonPropertyName("exact_address")] ListingAccessAddressDto ExactAddress,
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lng")] double Lng,
    [property: JsonPropertyName("check_in_time")] string CheckInTime,
    [property: JsonPropertyName("check_out_time")] string CheckOutTime,
    [property: JsonPropertyName("check_in_instructions")] string CheckInInstructions,
    [property: JsonPropertyName("host_contact_thread_id")] Guid? HostContactThreadId);

public sealed record ListingAccessAddressDto(
    [property: JsonPropertyName("line1")] string Line1,
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("country")] string Country,
    [property: JsonPropertyName("postal_code")] string PostalCode);
