using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Booking.Contracts;
using StayFlow.Modules.Booking.Data;
using StayFlow.Modules.Booking.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Booking.Services;

public sealed class CalendarAndPricingManager(
    IBookingCalendarRepository repository,
    IListingLookupProvider listingLookup,
    IPublisher publisher,
    IClock clock,
    ILogger<CalendarAndPricingManager> logger) : IBookingApi
{
    public const int MaxCalendarRangeDays = 366;

    public async Task<Result<IReadOnlyList<CalendarDayResponse>>> GetHostCalendarAsync(
        Guid listingId,
        Guid hostId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Fail<IReadOnlyList<CalendarDayResponse>>(ownerCheck.Error!);
        }

        var rangeError = ValidateCalendarRange(from, to);
        if (rangeError is not null)
        {
            return Fail<IReadOnlyList<CalendarDayResponse>>(rangeError);
        }

        var entries = await repository.GetOverlappingActiveEntriesAsync(listingId, from, to, cancellationToken);
        var pricing = await repository.FindPricingAsync(listingId, cancellationToken);

        var days = ExpandHostCalendarDays(from, to, entries, pricing);
        return Result<IReadOnlyList<CalendarDayResponse>>.Success(days);
    }

    public async Task<Result<IReadOnlyList<PublicAvailabilityDayResponse>>> GetPublicAvailabilityAsync(
        string slug,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var listing = await listingLookup.GetBySlugAsync(slug, cancellationToken);
        if (listing is null || !listing.IsPublished)
        {
            return Fail<IReadOnlyList<PublicAvailabilityDayResponse>>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        var rangeError = ValidateCalendarRange(from, to);
        if (rangeError is not null)
        {
            return Fail<IReadOnlyList<PublicAvailabilityDayResponse>>(rangeError);
        }

        var entries = await repository.GetOverlappingActiveEntriesAsync(listing.Id, from, to, cancellationToken);
        var totalDays = to.DayNumber - from.DayNumber;
        var days = new List<PublicAvailabilityDayResponse>(totalDays);

        for (var i = 0; i < totalDays; i++)
        {
            var date = from.AddDays(i);
            var blocked = entries.Any(e => e.CheckIn <= date && date < e.CheckOut);
            days.Add(new PublicAvailabilityDayResponse(date, blocked ? "unavailable" : "available"));
        }

        return Result<IReadOnlyList<PublicAvailabilityDayResponse>>.Success(days);
    }

    public async Task<Result<HostBlockResponse>> CreateHostBlockAsync(
        Guid listingId,
        Guid hostId,
        CreateHostBlockRequest request,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Fail<HostBlockResponse>(ownerCheck.Error!);
        }

        if (request is null || request.From >= request.To)
        {
            return Fail<HostBlockResponse>(
                "invalid_date_range",
                "'from' date must be strictly before 'to' date.",
                ErrorType.Validation);
        }

        var overlapping = await repository.GetOverlappingActiveEntriesAsync(listingId, request.From, request.To, cancellationToken);
        if (overlapping.Count > 0)
        {
            var conflict = overlapping[0];
            return Result<HostBlockResponse>.Failure(new Error(
                "dates_unavailable",
                $"Selected dates overlap an existing {conflict.Kind} from {conflict.CheckIn:yyyy-MM-dd} to {conflict.CheckOut:yyyy-MM-dd}.",
                ErrorType.Conflict,
                new Dictionary<string, object?>
                {
                    ["conflicting_from"] = conflict.CheckIn.ToString("yyyy-MM-dd"),
                    ["conflicting_to"] = conflict.CheckOut.ToString("yyyy-MM-dd")
                }));
        }

        CalendarEntry block;
        try
        {
            block = CalendarEntry.CreateHostBlock(listingId, request.From, request.To, request.Reason, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<HostBlockResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await repository.AddCalendarEntryAsync(block, cancellationToken);
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (BookingCalendarRepository.IsExclusionViolation(ex))
        {
            return Fail<HostBlockResponse>(
                "dates_unavailable",
                "The selected dates overlap an existing booking or host block.",
                ErrorType.Conflict);
        }

        logger.LogInformation(
            "Host {HostId} blocked dates {From}..{To} on listing {ListingId}",
            hostId,
            request.From,
            request.To,
            listingId);

        return Result<HostBlockResponse>.Success(new HostBlockResponse(
            block.Id,
            block.ListingId,
            block.CheckIn,
            block.CheckOut,
            block.Reason,
            block.CreatedAt));
    }

    public async Task<Result> DeleteHostBlockAsync(
        Guid listingId,
        Guid blockId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Result.Failure(ownerCheck.Error!);
        }

        var block = await repository.FindBlockByIdAsync(listingId, blockId, cancellationToken);
        if (block is null)
        {
            return Result.Failure(new Error("block_not_found", "Host block not found.", ErrorType.NotFound));
        }

        block.Deactivate();
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Host {HostId} removed block {BlockId} on listing {ListingId}", hostId, blockId, listingId);
        return Result.Success();
    }

    public async Task<Result<ListingPricingResponse>> GetPricingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Fail<ListingPricingResponse>(ownerCheck.Error!);
        }

        var pricing = await repository.FindPricingAsync(listingId, cancellationToken);
        return pricing is null
            ? Fail<ListingPricingResponse>("pricing_not_configured", "Pricing rules have not been configured for this listing.", ErrorType.NotFound)
            : Result<ListingPricingResponse>.Success(MapPricing(pricing));
    }

    public async Task<Result<ListingPricingResponse>> UpsertPricingAsync(
        Guid listingId,
        Guid hostId,
        UpsertListingPricingRequest request,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Fail<ListingPricingResponse>(ownerCheck.Error!);
        }

        if (request is null)
        {
            return Fail<ListingPricingResponse>("request_required", "Pricing payload is required.", ErrorType.Validation);
        }

        var existing = await repository.FindPricingAsync(listingId, cancellationToken);
        var isNew = existing is null;
        var now = clock.UtcNow;

        ListingPricing pricing;
        try
        {
            var seasonal = (request.SeasonalRules ?? [])
                .Select(r => new SeasonalPriceRule(r.From, r.To, r.Price))
                .ToArray();
            var overrides = (request.DateOverrides ?? [])
                .Select(o => new DatePriceOverride(o.Date, o.Price))
                .ToArray();
            var strategies = request.DynamicStrategies;

            pricing = ListingPricing.CreateOrUpdate(
                existing,
                listingId,
                request.BasePrice,
                request.WeekendPrice,
                request.Currency,
                request.CleaningFee,
                request.WeeklyDiscountPercent,
                request.MonthlyDiscountPercent,
                seasonal,
                overrides,
                strategies?.EarlyBirdMinDays,
                strategies?.EarlyBirdDiscountPercent ?? 0,
                strategies?.LastMinuteMaxDays,
                strategies?.LastMinuteDiscountPercent ?? 0,
                strategies?.OccupancyThresholdPercent,
                strategies?.OccupancySurgePercent ?? 0,
                now);
        }
        catch (DomainException ex)
        {
            return Fail<ListingPricingResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (isNew)
        {
            await repository.AddPricingAsync(pricing, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);

        await publisher.Publish(
            new ListingPricingUpdated(listingId, pricing.BasePrice, pricing.Currency, now),
            cancellationToken);

        logger.LogInformation("Updated pricing rules for listing {ListingId} (base={BasePrice} {Currency})",
            listingId, pricing.BasePrice, pricing.Currency);

        return Result<ListingPricingResponse>.Success(MapPricing(pricing));
    }

    public async Task<Result<BookingSettingsResponse>> UpsertBookingSettingsAsync(
        Guid listingId,
        Guid hostId,
        UpsertBookingSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        var ownerCheck = await EnsureOwnerAsync(listingId, hostId, cancellationToken);
        if (!ownerCheck.IsSuccess)
        {
            return Fail<BookingSettingsResponse>(ownerCheck.Error!);
        }

        if (request is null)
        {
            return Fail<BookingSettingsResponse>("request_required", "Booking settings payload is required.", ErrorType.Validation);
        }

        var existing = await repository.FindBookingSettingsAsync(listingId, cancellationToken);
        var isNew = existing is null;
        var now = clock.UtcNow;

        ListingBookingSettings settings;
        try
        {
            settings = ListingBookingSettings.CreateOrUpdate(
                existing,
                listingId,
                request.MinNights,
                request.MaxNights,
                request.AdvanceNoticeDays,
                request.BookingWindowDays,
                request.CheckInTime,
                request.CheckOutTime,
                request.InstantBook,
                now);
        }
        catch (DomainException ex)
        {
            return Fail<BookingSettingsResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (isNew)
        {
            await repository.AddBookingSettingsAsync(settings, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);

        await publisher.Publish(
            new ListingBookingSettingsUpdated(listingId, settings.InstantBook, now),
            cancellationToken);

        return Result<BookingSettingsResponse>.Success(new BookingSettingsResponse(
            settings.ListingId,
            settings.MinNights,
            settings.MaxNights,
            settings.AdvanceNoticeDays,
            settings.BookingWindowDays,
            settings.CheckInTime.ToString("HH:mm"),
            settings.CheckOutTime.ToString("HH:mm"),
            settings.InstantBook,
            settings.UpdatedAt));
    }

    public static IReadOnlyList<CalendarDayResponse> ExpandHostCalendarDays(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<CalendarEntry> entries,
        ListingPricing? pricing)
    {
        var totalDays = to.DayNumber - from.DayNumber;
        var days = new List<CalendarDayResponse>(totalDays);

        for (var i = 0; i < totalDays; i++)
        {
            var date = from.AddDays(i);
            var activeEntry = entries.FirstOrDefault(e => e.CheckIn <= date && date < e.CheckOut);

            var status = activeEntry switch
            {
                null => "available",
                { Kind: CalendarEntryKind.GuestBooking } => "booked",
                _ => "blocked"
            };

            long? price = pricing is null ? null : PricingCalculator.ResolveNightRate(pricing, date).PriceMinorUnits;

            days.Add(new CalendarDayResponse(
                date,
                status,
                price,
                pricing?.Currency,
                activeEntry?.BookingId,
                activeEntry?.Kind == CalendarEntryKind.HostBlock ? activeEntry.Id : null));
        }

        return days;
    }

    private async Task<Result<ListingLookupDto>> EnsureOwnerAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken)
    {
        var listing = await listingLookup.GetByIdAsync(listingId, cancellationToken);
        if (listing is null)
        {
            return Fail<ListingLookupDto>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<ListingLookupDto>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        return Result<ListingLookupDto>.Success(listing);
    }

    private static Error? ValidateCalendarRange(DateOnly from, DateOnly to)
    {
        if (from >= to)
        {
            return new Error("invalid_date_range", "'from' date must be strictly before 'to' date.", ErrorType.Validation);
        }

        if (to.DayNumber - from.DayNumber > MaxCalendarRangeDays)
        {
            return new Error(
                "calendar_range_too_large",
                $"Calendar range cannot exceed {MaxCalendarRangeDays} days.",
                ErrorType.Validation);
        }

        return null;
    }

    private static ListingPricingResponse MapPricing(ListingPricing p) => new(
        p.ListingId,
        p.BasePrice,
        p.WeekendPrice,
        p.Currency,
        p.CleaningFee,
        p.WeeklyDiscountPercent,
        p.MonthlyDiscountPercent,
        p.SeasonalRules.Select(r => new SeasonalRuleDto(r.From, r.To, r.Price)).ToArray(),
        p.DateOverrides.Select(o => new DateOverrideDto(o.Date, o.Price)).ToArray(),
        new DynamicPricingStrategiesDto(
            p.EarlyBirdMinDays,
            p.EarlyBirdDiscountPercent,
            p.LastMinuteMaxDays,
            p.LastMinuteDiscountPercent,
            p.OccupancyThresholdPercent,
            p.OccupancySurgePercent),
        p.UpdatedAt);

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
