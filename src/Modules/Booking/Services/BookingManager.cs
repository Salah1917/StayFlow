using System.Diagnostics;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Booking.Services;

public sealed class BookingManager(
    IBookingRepository bookingRepo,
    IBookingCalendarRepository calendarRepo,
    IListingLookupProvider listingLookup,
    IUserProfileSnapshotProvider userSnapshots,
    IConversationThreadResolver threadResolver,
    PricingCalculator pricingCalculator,
    IOutboxStore outboxStore,
    IOutboxEventSerializer outboxSerializer,
    IOutboxJobScheduler outboxScheduler,
    IBookingMetrics metrics,
    ICorrelationContext correlationContext,
    IPublisher publisher,
    IClock clock,
    IOptions<BookingFeeOptions> feeOptions,
    ILogger<BookingManager> logger) : IBookingPaymentSeam
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<Result<BookingQuoteResponse>> QuoteAsync(
        Guid guestId,
        BookingQuoteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Guests is null)
        {
            return Fail<BookingQuoteResponse>("request_required", "Quote payload is required.", ErrorType.Validation);
        }

        var validation = await ValidateBookingEligibilityAsync(
            guestId,
            request.ListingId,
            request.CheckIn,
            request.CheckOut,
            request.Guests,
            cancellationToken);

        if (!validation.IsSuccess)
        {
            return Fail<BookingQuoteResponse>(validation.Error!);
        }

        var (listing, pricing, _, _) = validation.Value;

        var overlapping = await calendarRepo.GetOverlappingActiveEntriesAsync(
            request.ListingId,
            request.CheckIn,
            request.CheckOut,
            cancellationToken);

        if (overlapping.Count > 0)
        {
            return Result<BookingQuoteResponse>.Success(new BookingQuoteResponse(
                Available: false,
                Reason: "dates_unavailable",
                null, null, null, null, null, null, null, null, null));
        }

        var quoteDate = BookingTimeZoneHelper.TodayInTimeZone(clock.UtcNow, listing.TimeZone);
        var quote = pricingCalculator.Calculate(
            pricing,
            request.CheckIn,
            request.CheckOut,
            quoteDate,
            feeOptions.Value.GuestServiceFeePercent);

        return Result<BookingQuoteResponse>.Success(new BookingQuoteResponse(
            Available: true,
            Reason: null,
            Nights: quote.Nights.Select(n => new QuoteNightDto(n.Date, n.PriceMinorUnits)).ToArray(),
            AccommodationSubtotal: quote.AccommodationSubtotal.Amount,
            Discount: quote.AccommodationSubtotal.Amount - quote.NetAccommodation.Amount,
            CleaningFee: quote.CleaningFee.Amount,
            GuestServiceFee: quote.GuestServiceFee.Amount,
            Total: quote.Total.Amount,
            Currency: quote.Total.Currency,
            CancellationPolicy: listing.CancellationPolicy,
            RefundPreview: GetPolicyText(listing.CancellationPolicy)));
    }

    public async Task<Result<BookingResponse>> CreateBookingAsync(
        Guid guestId,
        CreateBookingRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Guests is null)
        {
            return Fail<BookingResponse>("request_required", "Booking payload is required.", ErrorType.Validation);
        }

        var validation = await ValidateBookingEligibilityAsync(
            guestId,
            request.ListingId,
            request.CheckIn,
            request.CheckOut,
            request.Guests,
            cancellationToken);

        if (!validation.IsSuccess)
        {
            return Fail<BookingResponse>(validation.Error!);
        }

        var (listing, pricing, settings, _) = validation.Value;

        var existingPending = await bookingRepo.FindPendingDuplicateByGuestAsync(
            guestId,
            request.ListingId,
            request.CheckIn,
            request.CheckOut,
            cancellationToken);

        if (existingPending is not null)
        {
            return Result<BookingResponse>.Failure(new Error(
                "duplicate_pending_booking",
                "You already have a pending booking for overlapping dates on this listing.",
                ErrorType.Conflict,
                new Dictionary<string, object?> { ["existing_booking_id"] = existingPending.Id }));
        }

        var now = clock.UtcNow;
        var quoteDate = BookingTimeZoneHelper.TodayInTimeZone(now, listing.TimeZone);
        var quote = pricingCalculator.Calculate(
            pricing,
            request.CheckIn,
            request.CheckOut,
            quoteDate,
            feeOptions.Value.GuestServiceFeePercent);

        var hostFeeBase = quote.NetAccommodation + quote.CleaningFee;
        var hostServiceFee = hostFeeBase.Percentage(feeOptions.Value.HostServiceFeePercent).Amount;
        var nights = quote.Nights.Select(n => new QuoteNightDto(n.Date, n.PriceMinorUnits)).ToArray();
        var nightsJson = JsonSerializer.Serialize(nights, JsonOptions);

        var instantBook = settings?.InstantBook ?? true;
        var checkInTime = settings?.CheckInTime ?? new TimeOnly(15, 0);
        var checkOutTime = settings?.CheckOutTime ?? new TimeOnly(11, 0);

        Domain.Booking booking;
        CalendarEntry calendarEntry;
        try
        {
            booking = Domain.Booking.Create(
                listing.Id,
                guestId,
                listing.HostId,
                request.CheckIn,
                request.CheckOut,
                request.Guests.Adults,
                request.Guests.Children,
                request.Guests.Infants,
                request.MessageToHost,
                instantBook,
                quote,
                hostServiceFee,
                nightsJson,
                listing.CancellationPolicy,
                GetPolicyText(listing.CancellationPolicy),
                listing.TimeZone,
                checkInTime,
                checkOutTime,
                now);

            calendarEntry = CalendarEntry.CreateGuestBooking(
                listing.Id,
                booking.Id,
                request.CheckIn,
                request.CheckOut,
                now);
        }
        catch (DomainException ex)
        {
            return Fail<BookingResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await using var tx = await bookingRepo.BeginTransactionIfRelationalAsync(cancellationToken);
        try
        {
            // Non-relational (InMemory unit test) pre-check for overlap; in PostgreSQL the exclusion constraint is authoritative.
            if (tx is null)
            {
                var overlapping = await calendarRepo.GetOverlappingActiveEntriesAsync(
                    listing.Id, request.CheckIn, request.CheckOut, cancellationToken);
                if (overlapping.Count > 0)
                {
                    metrics.IncrementBookingConflict();
                    logger.LogWarning(
                        "Booking conflict detected on pre-check for listing {ListingId} ({CheckIn}..{CheckOut}) by guest {GuestId}",
                        listing.Id,
                        request.CheckIn,
                        request.CheckOut,
                        guestId);
                    return Fail<BookingResponse>(
                        "dates_unavailable",
                        "The selected dates overlap an existing booking or host block.",
                        ErrorType.Conflict);
                }
            }

            await bookingRepo.AddBookingAsync(booking, cancellationToken);
            await calendarRepo.AddCalendarEntryAsync(calendarEntry, cancellationToken);
            await bookingRepo.SaveChangesAsync(cancellationToken);

            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateException ex) when (BookingCalendarRepository.IsExclusionViolation(ex))
        {
            if (tx is not null)
            {
                await tx.RollbackAsync(cancellationToken);
            }

            metrics.IncrementBookingConflict();
            logger.LogWarning(
                "Double-booking prevented by PostgreSQL exclusion constraint for listing {ListingId} ({CheckIn}..{CheckOut})",
                listing.Id,
                request.CheckIn,
                request.CheckOut);

            return Fail<BookingResponse>(
                "dates_unavailable",
                "The selected dates overlap an existing booking or host block.",
                ErrorType.Conflict);
        }

        await publisher.Publish(
            new BookingHeld(
                booking.Id,
                booking.ListingId,
                booking.GuestId,
                booking.HostId,
                booking.CheckIn,
                booking.CheckOut,
                booking.TotalAmount,
                booking.Currency,
                booking.HoldExpiresAt!.Value,
                now),
            cancellationToken);

        logger.LogInformation(
            "Created booking {BookingId} ({Status}) for listing {ListingId} by guest {GuestId}",
            booking.Id,
            booking.Status,
            booking.ListingId,
            guestId);

        return Result<BookingResponse>.Success(MapBooking(booking));
    }

    public async Task<Result> HandlePaymentSucceededAsync(
        PaymentSucceeded notification,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(notification.BookingId, includeHistory: true, cancellationToken);
        if (booking is null)
        {
            logger.LogWarning(
                "PaymentSucceeded {PaymentId} arrived for missing booking {BookingId}",
                notification.PaymentId,
                notification.BookingId);
            return Result.Failure(new Error("booking_not_found", "Booking not found.", ErrorType.NotFound));
        }

        var now = clock.UtcNow;

        if (booking.Status == BookingStatus.Confirmed || booking.Status == BookingStatus.InStay || booking.Status == BookingStatus.Completed)
        {
            logger.LogDebug(
                "Ignored duplicate PaymentSucceeded {PaymentId} for booking {BookingId} already in status {Status}",
                notification.PaymentId,
                booking.Id,
                booking.Status);
            // Idempotent no-op
            return Result.Success();
        }

        if (booking.Status == BookingStatus.PendingPayment)
        {
            var transition = booking.ApplyTransition(
                BookingTrigger.PaymentSucceeded,
                actor: $"payment:{notification.PaymentId}",
                reason: "Payment succeeded",
                now);

            if (!transition.IsSuccess)
            {
                return transition;
            }

            await bookingRepo.SaveChangesAsync(cancellationToken);
            await EnqueueBookingConfirmedOutboxAsync(booking, now, cancellationToken);
            logger.LogInformation(
                "Transitioned booking {BookingId} from {FromStatus} to {ToStatus} on PaymentSucceeded {PaymentId}",
                booking.Id,
                BookingStatus.PendingPayment,
                booking.Status,
                notification.PaymentId);
            return Result.Success();
        }

        if (booking.Status == BookingStatus.Expired)
        {
            // Late payment edge case (Story 6.4): attempt to re-acquire the calendar entry
            var reacquiredEntry = CalendarEntry.CreateGuestBooking(
                booking.ListingId,
                booking.Id,
                booking.CheckIn,
                booking.CheckOut,
                now);

            await using var tx = await bookingRepo.BeginTransactionIfRelationalAsync(cancellationToken);
            try
            {
                if (tx is null)
                {
                    var overlapping = await calendarRepo.GetOverlappingActiveEntriesAsync(
                        booking.ListingId, booking.CheckIn, booking.CheckOut, cancellationToken);
                    if (overlapping.Count > 0)
                    {
                        await PublishLatePaymentRefundAsync(booking, notification.PaymentId, now, cancellationToken);
                        return Result.Success();
                    }
                }

                await calendarRepo.AddCalendarEntryAsync(reacquiredEntry, cancellationToken);
                booking.ConfirmFromExpiredAfterCalendarReacquired($"payment:{notification.PaymentId}", now);
                await bookingRepo.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                await EnqueueBookingConfirmedOutboxAsync(booking, now, cancellationToken);
                logger.LogInformation(
                    "Late payment succeeded for expired booking {BookingId}; dates were free and booking confirmed",
                    booking.Id);
                return Result.Success();
            }
            catch (DbUpdateException ex) when (BookingCalendarRepository.IsExclusionViolation(ex))
            {
                if (tx is not null)
                {
                    await tx.RollbackAsync(cancellationToken);
                }

                await PublishLatePaymentRefundAsync(booking, notification.PaymentId, now, cancellationToken);
                return Result.Success();
            }
        }

        // Cancelled or declined booking received payment -> request refund
        await PublishLatePaymentRefundAsync(booking, notification.PaymentId, now, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CancellationPreviewResponse>> GetCancellationPreviewAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: false, cancellationToken);
        if (booking is null)
        {
            return Fail<CancellationPreviewResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != requesterId && booking.HostId != requesterId)
        {
            return Fail<CancellationPreviewResponse>("booking_participant_only", "Only booking participants can preview cancellation.", ErrorType.Forbidden);
        }

        var isHost = booking.HostId == requesterId;
        var calc = CancellationPolicyCalculator.Calculate(booking, clock.UtcNow, isHostCancellation: isHost);

        return Result<CancellationPreviewResponse>.Success(new CancellationPreviewResponse(
            booking.Id,
            calc.RefundAmount,
            calc.Currency,
            calc.GuestServiceFeeRefunded,
            calc.RefundPercentage,
            calc.PolicyApplied,
            calc.Explanation));
    }

    public async Task<Result<BookingResponse>> CancelBookingAsync(
        Guid bookingId,
        Guid requesterId,
        CancelBookingRequest request,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: true, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != requesterId && booking.HostId != requesterId)
        {
            return Fail<BookingResponse>("booking_participant_only", "Only booking participants can cancel this booking.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        var checkOutUtc = BookingTimeZoneHelper.ToUtcInstant(booking.CheckOut, booking.CheckOutTime, booking.ListingTimeZone);
        if (now >= checkOutUtc || booking.Status == BookingStatus.Completed)
        {
            return Fail<BookingResponse>(
                "cancel_after_checkout_not_allowed",
                "Bookings cannot be cancelled after check-out.",
                ErrorType.Conflict);
        }

        var isHost = booking.HostId == requesterId;
        var trigger = isHost ? BookingTrigger.HostCancel : BookingTrigger.GuestCancel;
        var refund = CancellationPolicyCalculator.Calculate(booking, now, isHostCancellation: isHost);

        var transition = booking.ApplyTransition(
            trigger,
            actor: $"{(isHost ? "host" : "guest")}:{requesterId}",
            reason: request?.Reason,
            now,
            refundAmount: refund.RefundAmount);

        if (!transition.IsSuccess)
        {
            return Fail<BookingResponse>(transition.Error!);
        }

        var calendarEntry = await bookingRepo.FindActiveCalendarEntryByBookingAsync(booking.Id, cancellationToken);
        calendarEntry?.Deactivate();

        await bookingRepo.SaveChangesAsync(cancellationToken);

        await publisher.Publish(
            new BookingCancelled(
                booking.Id,
                booking.ListingId,
                booking.GuestId,
                booking.HostId,
                isHost ? "host" : "guest",
                refund.RefundAmount,
                booking.Currency,
                request?.Reason,
                now),
            cancellationToken);

        logger.LogInformation(
            "Booking {BookingId} cancelled by {ActorRole} ({UserId}); refund={RefundAmount} {Currency}",
            booking.Id,
            isHost ? "host" : "guest",
            requesterId,
            refund.RefundAmount,
            booking.Currency);

        return Result<BookingResponse>.Success(MapBooking(booking));
    }

    public async Task<Result<BookingResponse>> AcceptBookingRequestAsync(
        Guid bookingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: true, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.HostId != hostId)
        {
            return Fail<BookingResponse>("listing_owner_only", "Only the listing host can accept booking requests.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        if (booking.Status == BookingStatus.Requested && booking.HoldExpiresAt.HasValue && booking.HoldExpiresAt.Value <= now)
        {
            return Fail<BookingResponse>("request_expired", "The booking request window has expired.", ErrorType.Conflict);
        }

        var transition = booking.ApplyTransition(
            BookingTrigger.HostAccept,
            actor: $"host:{hostId}",
            reason: "Host accepted booking request",
            now);

        if (!transition.IsSuccess)
        {
            return Fail<BookingResponse>(transition.Error!);
        }

        await bookingRepo.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Host {HostId} accepted booking request {BookingId} for listing {ListingId} ({FromStatus} -> {ToStatus})",
            hostId,
            booking.Id,
            booking.ListingId,
            BookingStatus.Requested,
            booking.Status);
        return Result<BookingResponse>.Success(MapBooking(booking));
    }

    public async Task<Result<BookingResponse>> DeclineBookingRequestAsync(
        Guid bookingId,
        Guid hostId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: true, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.HostId != hostId)
        {
            return Fail<BookingResponse>("listing_owner_only", "Only the listing host can decline booking requests.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        var transition = booking.ApplyTransition(
            BookingTrigger.HostDecline,
            actor: $"host:{hostId}",
            reason: string.IsNullOrWhiteSpace(reason) ? "Declined by host" : reason.Trim(),
            now);

        if (!transition.IsSuccess)
        {
            return Fail<BookingResponse>(transition.Error!);
        }

        var calendarEntry = await bookingRepo.FindActiveCalendarEntryByBookingAsync(booking.Id, cancellationToken);
        calendarEntry?.Deactivate();

        await bookingRepo.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Host {HostId} declined booking request {BookingId} for listing {ListingId} ({FromStatus} -> {ToStatus})",
            hostId,
            booking.Id,
            booking.ListingId,
            BookingStatus.Requested,
            booking.Status);
        return Result<BookingResponse>.Success(MapBooking(booking));
    }

    public async Task<Result<PagedResult<TripSummaryResponse>>> GetGuestTripsAsync(
        Guid guestId,
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var todayUtc = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var (items, total) = await bookingRepo.GetGuestTripsAsync(guestId, statusFilter, todayUtc, page, pageSize, cancellationToken);

        var titleCache = new Dictionary<Guid, string>();
        var mapped = new List<TripSummaryResponse>(items.Count);
        foreach (var b in items)
        {
            if (!titleCache.TryGetValue(b.ListingId, out var title))
            {
                title = (await listingLookup.GetByIdAsync(b.ListingId, cancellationToken))?.Title ?? "Stay";
                titleCache[b.ListingId] = title;
            }

            mapped.Add(new TripSummaryResponse(
                b.Id,
                b.ListingId,
                title,
                b.CheckIn,
                b.CheckOut,
                BookingStateMachine.ToSnakeCase(b.Status),
                b.ConfirmationCode,
                b.TotalAmount,
                b.Currency,
                b.HoldExpiresAt));
        }

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<TripSummaryResponse>>.Success(
            new PagedResult<TripSummaryResponse>(mapped, page, pageSize, total, totalPages));
    }

    public async Task<Result<PagedResult<HostReservationSummaryResponse>>> GetHostReservationsAsync(
        Guid hostId,
        Guid? listingId,
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        BookingStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!TryParseBookingStatus(statusFilter, out var s))
            {
                return Fail<PagedResult<HostReservationSummaryResponse>>(
                    "invalid_status",
                    $"Unknown booking status filter '{statusFilter}'.",
                    ErrorType.Validation);
            }
            parsedStatus = s;
        }

        var (items, total) = await bookingRepo.GetHostReservationsAsync(hostId, listingId, parsedStatus, page, pageSize, cancellationToken);
        var guestNames = new Dictionary<Guid, string>();
        var mapped = new List<HostReservationSummaryResponse>(items.Count);

        foreach (var b in items)
        {
            if (!guestNames.TryGetValue(b.GuestId, out var firstName))
            {
                var snap = await userSnapshots.GetProfileSnapshotAsync(b.GuestId, cancellationToken);
                firstName = ExtractFirstName(snap?.FullName);
                guestNames[b.GuestId] = firstName;
            }

            mapped.Add(new HostReservationSummaryResponse(
                b.Id,
                b.ListingId,
                b.GuestId,
                firstName,
                b.CheckIn,
                b.CheckOut,
                new GuestCountsDto(b.Adults, b.Children, b.Infants),
                BookingStateMachine.ToSnakeCase(b.Status),
                b.ConfirmationCode,
                b.HostPayoutEstimate,
                b.Currency,
                b.HoldExpiresAt));
        }

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<HostReservationSummaryResponse>>.Success(
            new PagedResult<HostReservationSummaryResponse>(mapped, page, pageSize, total, totalPages));
    }

    public async Task<Result<BookingDetailsResponse>> GetBookingDetailsAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: true, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingDetailsResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != requesterId && booking.HostId != requesterId)
        {
            return Fail<BookingDetailsResponse>("booking_participant_only", "Only booking participants can view booking details.", ErrorType.Forbidden);
        }

        var nights = JsonSerializer.Deserialize<IReadOnlyList<QuoteNightDto>>(booking.NightlyBreakdownJson, JsonOptions) ?? [];
        var history = booking.StatusHistory
            .OrderBy(h => h.OccurredAt)
            .Select(h => new BookingStatusHistoryDto(
                BookingStateMachine.ToSnakeCase(h.FromStatus),
                BookingStateMachine.ToSnakeCase(h.ToStatus),
                h.Reason,
                h.Actor,
                h.OccurredAt))
            .ToArray();

        return Result<BookingDetailsResponse>.Success(new BookingDetailsResponse(
            booking.Id,
            booking.ListingId,
            booking.GuestId,
            booking.HostId,
            booking.CheckIn,
            booking.CheckOut,
            new GuestCountsDto(booking.Adults, booking.Children, booking.Infants),
            BookingStateMachine.ToSnakeCase(booking.Status),
            booking.ConfirmationCode,
            nights,
            booking.AccommodationSubtotal,
            booking.DiscountAmount,
            booking.CleaningFee,
            booking.GuestServiceFee,
            booking.TotalAmount,
            booking.Currency,
            booking.CancellationPolicy,
            booking.CancellationPolicyText,
            booking.HoldExpiresAt,
            booking.RefundAmount,
            history,
            booking.CreatedAt));
    }

    public async Task<Result<ListingAccessResponse>> GetListingAccessAsync(
        Guid bookingId,
        Guid requesterId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: false, cancellationToken);
        if (booking is null)
        {
            return Fail<ListingAccessResponse>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != requesterId && booking.HostId != requesterId)
        {
            return Fail<ListingAccessResponse>("booking_participant_only", "Only booking participants can access listing check-in details.", ErrorType.Forbidden);
        }

        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.InStay))
        {
            return Fail<ListingAccessResponse>(
                "booking_not_confirmed",
                "Exact address and check-in details are available only for confirmed or active stays.",
                ErrorType.Forbidden);
        }

        var access = await listingLookup.GetAccessDetailsAsync(booking.ListingId, cancellationToken);
        if (access is null)
        {
            return Fail<ListingAccessResponse>("listing_not_found", "Listing details not found.", ErrorType.NotFound);
        }

        var threadId = await threadResolver.GetThreadIdAsync(booking.ListingId, booking.GuestId, booking.HostId, cancellationToken);
        var instructions = string.IsNullOrWhiteSpace(access.QuietHours)
            ? $"Check-in after {booking.CheckInTime:HH:mm}, check-out before {booking.CheckOutTime:HH:mm}."
            : $"Check-in after {booking.CheckInTime:HH:mm}, check-out before {booking.CheckOutTime:HH:mm}. Quiet hours: {access.QuietHours}.";

        return Result<ListingAccessResponse>.Success(new ListingAccessResponse(
            booking.Id,
            booking.ListingId,
            access.Title,
            new ListingAccessAddressDto(access.Line1, access.City, access.Region, access.Country, access.PostalCode),
            access.Lat,
            access.Lng,
            booking.CheckInTime.ToString("HH:mm"),
            booking.CheckOutTime.ToString("HH:mm"),
            instructions,
            threadId));
    }

    // ==================== IBookingPaymentSeam (Phase 5 Payments) ====================

    public async Task<Result<BookingCheckoutSnapshot>> GetForCheckoutAsync(
        Guid bookingId,
        Guid guestId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: false, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingCheckoutSnapshot>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != guestId)
        {
            return Fail<BookingCheckoutSnapshot>("booking_owner_only", "This booking belongs to another user.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        if (booking.Status != BookingStatus.PendingPayment)
        {
            return Fail<BookingCheckoutSnapshot>(
                "booking_not_payable",
                $"Booking is in '{BookingStateMachine.ToSnakeCase(booking.Status)}' status.",
                ErrorType.Conflict);
        }

        if (booking.HoldExpiresAt.HasValue && booking.HoldExpiresAt.Value <= now)
        {
            return Fail<BookingCheckoutSnapshot>("hold_expired", "The booking hold has expired.", ErrorType.Conflict);
        }

        return Result<BookingCheckoutSnapshot>.Success(new BookingCheckoutSnapshot(
            booking.Id,
            booking.ListingId,
            booking.GuestId,
            booking.HostId,
            booking.TotalAmount,
            booking.NetAccommodation,
            booking.CleaningFee,
            booking.GuestServiceFee,
            booking.HostServiceFee,
            booking.Currency,
            BookingStateMachine.ToSnakeCase(booking.Status),
            booking.HoldExpiresAt));
    }

    public async Task<Result<DateTimeOffset>> ExtendHoldForCheckoutAsync(
        Guid bookingId,
        Guid guestId,
        TimeSpan extension,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: false, cancellationToken);
        if (booking is null)
        {
            return Fail<DateTimeOffset>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != guestId)
        {
            return Fail<DateTimeOffset>("booking_owner_only", "This booking belongs to another user.", ErrorType.Forbidden);
        }

        var extended = booking.ExtendHold(extension, clock.UtcNow);
        if (!extended.IsSuccess)
        {
            return Fail<DateTimeOffset>(extended.Error!);
        }

        await bookingRepo.SaveChangesAsync(cancellationToken);
        return Result<DateTimeOffset>.Success(booking.HoldExpiresAt!.Value);
    }

    public async Task<Result<BookingCheckInWindowInfo>> GetCheckInWindowAsync(
        Guid bookingId,
        Guid guestId,
        CancellationToken cancellationToken = default)
    {
        var booking = await bookingRepo.FindByIdAsync(bookingId, includeHistory: false, cancellationToken);
        if (booking is null)
        {
            return Fail<BookingCheckInWindowInfo>("booking_not_found", "Booking not found.", ErrorType.NotFound);
        }

        if (booking.GuestId != guestId)
        {
            return Fail<BookingCheckInWindowInfo>("booking_owner_only", "Only the booking guest can report an issue.", ErrorType.Forbidden);
        }

        var checkInUtc = BookingTimeZoneHelper.ToUtcInstant(booking.CheckIn, booking.CheckInTime, booking.ListingTimeZone);
        return Result<BookingCheckInWindowInfo>.Success(new BookingCheckInWindowInfo(
            booking.Id,
            booking.ListingId,
            booking.GuestId,
            booking.HostId,
            BookingStateMachine.ToSnakeCase(booking.Status),
            checkInUtc));
    }

    // ==================== Lifecycle Jobs (Story 6.7) ====================

    public async Task<int> ExpirePendingHoldsAsync(int batchSize = 50, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var expiredCandidates = await bookingRepo.GetExpiredHoldsBatchAsync(now, batchSize, cancellationToken);
        var expiredList = new List<Domain.Booking>();

        foreach (var booking in expiredCandidates)
        {
            var transition = booking.ApplyTransition(
                BookingTrigger.HoldExpired,
                actor: "system:hold-expiry-job",
                reason: "Booking hold expired before payment completed",
                now);

            if (!transition.IsSuccess)
            {
                continue;
            }

            var entry = await bookingRepo.FindActiveCalendarEntryByBookingAsync(booking.Id, cancellationToken);
            entry?.Deactivate();
            expiredList.Add(booking);
        }

        if (expiredList.Count == 0)
        {
            return 0;
        }

        try
        {
            await bookingRepo.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent worker already transitioned expired hold batch");
            return 0;
        }

        metrics.IncrementHoldsExpired(expiredList.Count);
        foreach (var booking in expiredList)
        {
            await publisher.Publish(
                new BookingExpired(booking.Id, booking.ListingId, booking.GuestId, booking.CheckIn, booking.CheckOut, now),
                cancellationToken);
        }

        logger.LogInformation("Expired {ExpiredCount} pending booking hold(s)", expiredList.Count);
        return expiredList.Count;
    }

    public async Task<int> TransitionDueCheckInsAsync(int batchSize = 100, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var candidates = await bookingRepo.GetConfirmedForCheckInScanAsync(batchSize, cancellationToken);
        var transitioned = new List<Domain.Booking>();

        foreach (var booking in candidates)
        {
            var checkInUtc = BookingTimeZoneHelper.ToUtcInstant(booking.CheckIn, booking.CheckInTime, booking.ListingTimeZone);
            if (now < checkInUtc)
            {
                continue;
            }

            if (booking.ApplyTransition(BookingTrigger.CheckInReached, "system:lifecycle-job", "Check-in time reached", now).IsSuccess)
            {
                transitioned.Add(booking);
            }
        }

        if (transitioned.Count == 0)
        {
            return 0;
        }

        try
        {
            await bookingRepo.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent worker already transitioned check-in batch");
            return 0;
        }

        foreach (var booking in transitioned)
        {
            await publisher.Publish(
                new BookingCheckedIn(booking.Id, booking.ListingId, booking.GuestId, booking.HostId, now),
                cancellationToken);
        }

        logger.LogInformation("Transitioned {CheckedInCount} confirmed booking(s) to in_stay", transitioned.Count);
        return transitioned.Count;
    }

    public async Task<int> TransitionDueCheckOutsAsync(int batchSize = 100, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var candidates = await bookingRepo.GetInStayForCheckOutScanAsync(batchSize, cancellationToken);
        var transitioned = new List<Domain.Booking>();

        foreach (var booking in candidates)
        {
            var checkOutUtc = BookingTimeZoneHelper.ToUtcInstant(booking.CheckOut, booking.CheckOutTime, booking.ListingTimeZone);
            if (now < checkOutUtc)
            {
                continue;
            }

            if (booking.ApplyTransition(BookingTrigger.CheckOutReached, "system:lifecycle-job", "Check-out time reached", now).IsSuccess)
            {
                transitioned.Add(booking);
            }
        }

        if (transitioned.Count == 0)
        {
            return 0;
        }

        try
        {
            await bookingRepo.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Concurrent worker already transitioned check-out batch");
            return 0;
        }

        foreach (var booking in transitioned)
        {
            await publisher.Publish(
                new BookingCompleted(booking.Id, booking.ListingId, booking.GuestId, booking.HostId, now),
                cancellationToken);
        }

        logger.LogInformation("Transitioned {CompletedCount} in_stay booking(s) to completed", transitioned.Count);
        return transitioned.Count;
    }

    public async Task CancelFutureBookingsForBannedHostAsync(
        Guid hostId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var todayUtc = DateOnly.FromDateTime(now.UtcDateTime);
        var futureBookings = await bookingRepo.GetFutureBookingsByHostAsync(hostId, todayUtc, cancellationToken);

        var cancelled = new List<(Domain.Booking Booking, long RefundAmount)>();
        foreach (var booking in futureBookings)
        {
            var isConfirmed = booking.Status == BookingStatus.Confirmed;
            var trigger = isConfirmed ? BookingTrigger.HostCancel : BookingTrigger.GuestCancel;
            var refundAmount = isConfirmed ? booking.TotalAmount : 0L;

            var transition = booking.ApplyTransition(
                trigger,
                actor: "system:host-banned",
                reason: string.IsNullOrWhiteSpace(reason) ? "Host account banned" : reason,
                now,
                refundAmount: refundAmount);

            if (!transition.IsSuccess)
            {
                continue;
            }

            var entry = await bookingRepo.FindActiveCalendarEntryByBookingAsync(booking.Id, cancellationToken);
            entry?.Deactivate();
            cancelled.Add((booking, refundAmount));
        }

        if (cancelled.Count == 0)
        {
            return;
        }

        await bookingRepo.SaveChangesAsync(cancellationToken);

        foreach (var (booking, refundAmount) in cancelled)
        {
            await publisher.Publish(
                new BookingCancelled(
                    booking.Id,
                    booking.ListingId,
                    booking.GuestId,
                    booking.HostId,
                    "host",
                    refundAmount,
                    booking.Currency,
                    reason ?? "Host account banned",
                    now),
                cancellationToken);
        }

        logger.LogWarning(
            "Cancelled {CancelledCount} future booking(s) with full refunds for banned host {HostId}",
            cancelled.Count,
            hostId);
    }

    // ==================== Helpers ====================

    private async Task<Result<(ListingLookupDto Listing, ListingPricing Pricing, ListingBookingSettings? Settings, int Nights)>>
        ValidateBookingEligibilityAsync(
            Guid guestId,
            Guid listingId,
            DateOnly checkIn,
            DateOnly checkOut,
            GuestCountsDto guests,
            CancellationToken cancellationToken)
    {
        if (checkIn >= checkOut)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "invalid_dates",
                "check_in must be strictly before check_out.",
                ErrorType.Validation);
        }

        if (guests.Adults < 1 || guests.Children < 0 || guests.Infants < 0)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "invalid_guests",
                "At least 1 adult is required and guest counts cannot be negative.",
                ErrorType.Validation);
        }

        var listing = await listingLookup.GetByIdAsync(listingId, cancellationToken);
        if (listing is null || !listing.IsPublished)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "listing_not_found",
                "Published listing not found.",
                ErrorType.NotFound);
        }

        if (listing.HostId == guestId)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "cannot_book_own_listing",
                "Hosts cannot book their own listing.",
                ErrorType.Forbidden);
        }

        if (guests.Adults + guests.Children > listing.MaxGuests)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "max_guests_exceeded",
                $"Maximum allowed guests for this listing is {listing.MaxGuests} (infants excluded).",
                ErrorType.Validation);
        }

        var settings = await calendarRepo.FindBookingSettingsAsync(listingId, cancellationToken);
        var minNights = settings?.MinNights ?? 1;
        var maxNights = settings?.MaxNights ?? 365;
        var advanceNoticeDays = settings?.AdvanceNoticeDays ?? 0;
        var bookingWindowDays = settings?.BookingWindowDays ?? 365;

        var nights = checkOut.DayNumber - checkIn.DayNumber;
        if (nights < minNights || nights > maxNights)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "stay_length_out_of_bounds",
                $"Stay length must be between {minNights} and {maxNights} nights.",
                ErrorType.Validation);
        }

        var localToday = BookingTimeZoneHelper.TodayInTimeZone(clock.UtcNow, listing.TimeZone);
        var daysUntilCheckIn = checkIn.DayNumber - localToday.DayNumber;

        if (daysUntilCheckIn < advanceNoticeDays)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "advance_notice_not_met",
                $"Check-in requires at least {advanceNoticeDays} day(s) advance notice.",
                ErrorType.Validation);
        }

        if (daysUntilCheckIn > bookingWindowDays)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "outside_booking_window",
                $"Check-in cannot be more than {bookingWindowDays} days in advance.",
                ErrorType.Validation);
        }

        var pricing = await calendarRepo.FindPricingAsync(listingId, cancellationToken);
        if (pricing is null)
        {
            return Fail<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>(
                "pricing_not_configured",
                "Listing pricing is not configured.",
                ErrorType.Validation);
        }

        return Result<(ListingLookupDto, ListingPricing, ListingBookingSettings?, int)>.Success(
            (listing, pricing, settings, nights));
    }

    private async Task EnqueueBookingConfirmedOutboxAsync(
        Domain.Booking booking,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var listing = await listingLookup.GetByIdAsync(booking.ListingId, cancellationToken);
        var evt = new BookingConfirmed(
            booking.Id,
            booking.ListingId,
            booking.GuestId,
            booking.HostId,
            listing?.Title ?? "Stay",
            booking.CheckIn,
            booking.CheckOut,
            booking.TotalAmount,
            booking.Currency,
            booking.ConfirmationCode,
            now);

        var message = OutboxMessage.Create(
            Guid.NewGuid(),
            typeof(BookingConfirmed).AssemblyQualifiedName!,
            outboxSerializer.Serialize(evt),
            now,
            correlationContext.CorrelationId,
            Activity.Current?.Id,
            Activity.Current?.TraceStateString);

        await outboxStore.EnqueueAsync(message, cancellationToken);
        await outboxStore.SaveChangesAsync(cancellationToken);
        outboxScheduler.EnqueueProcessMessage(message.Id);
    }

    private async Task PublishLatePaymentRefundAsync(
        Domain.Booking booking,
        Guid paymentId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        logger.LogWarning(
            "Late payment {PaymentId} arrived for booking {BookingId} in status {Status} with dates unavailable; requesting full refund",
            paymentId,
            booking.Id,
            booking.Status);

        await publisher.Publish(
            new PaymentRefundRequested(
                paymentId,
                booking.Id,
                booking.GuestId,
                booking.TotalAmount,
                booking.Currency,
                "Late payment arrived after hold expired and dates were no longer available.",
                now),
            cancellationToken);
    }

    private static BookingResponse MapBooking(Domain.Booking b) => new(
        b.Id,
        b.ListingId,
        b.GuestId,
        b.HostId,
        b.CheckIn,
        b.CheckOut,
        new GuestCountsDto(b.Adults, b.Children, b.Infants),
        BookingStateMachine.ToSnakeCase(b.Status),
        b.ConfirmationCode,
        b.AccommodationSubtotal,
        b.DiscountAmount,
        b.CleaningFee,
        b.GuestServiceFee,
        b.TotalAmount,
        b.Currency,
        b.CancellationPolicy,
        b.HoldExpiresAt,
        b.CreatedAt);

    private static string GetPolicyText(string policy) => policy.ToLowerInvariant() switch
    {
        "flexible" => "100% refund up to 1 day before check-in; otherwise first night is non-refundable.",
        "moderate" => "100% refund up to 5 days before check-in; otherwise 50% refund.",
        "strict" => "100% refund 14+ days before check-in, 50% refund 7–13 days before, 0% under 7 days.",
        _ => string.Empty
    };

    private static string ExtractFirstName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "Guest";
        }

        var trimmed = fullName.Trim();
        var idx = trimmed.IndexOf(' ');
        return idx <= 0 ? trimmed : trimmed[..idx];
    }

    private static bool TryParseBookingStatus(string raw, out BookingStatus status)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "requested": status = BookingStatus.Requested; return true;
            case "pending_payment": status = BookingStatus.PendingPayment; return true;
            case "confirmed": status = BookingStatus.Confirmed; return true;
            case "in_stay": status = BookingStatus.InStay; return true;
            case "completed": status = BookingStatus.Completed; return true;
            case "expired": status = BookingStatus.Expired; return true;
            case "declined": status = BookingStatus.Declined; return true;
            case "cancelled_by_guest": status = BookingStatus.CancelledByGuest; return true;
            case "cancelled_by_host": status = BookingStatus.CancelledByHost; return true;
            default: status = default; return false;
        }
    }

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
