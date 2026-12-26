using MediatR;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Listings.Contracts;
using StayFlow.Modules.Listings.Data;
using StayFlow.Modules.Listings.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Listings.Services;

public sealed class ListingsManager(
    IListingsRepository repository,
    AmenitiesCache amenitiesCache,
    PublicListingCache publicCache,
    IListingPhotosProvider photosProvider,
    IHostSummaryProvider hostSummaryProvider,
    IListingBookingInfoProvider bookingInfoProvider,
    IListingRatingsProvider ratingsProvider,
    IPublisher publisher,
    IClock clock,
    ILogger<ListingsManager> logger) : IListingsApi
{
    public async Task<Result<HostListingResponse>> CreateListingAsync(
        Guid hostId,
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return Fail<HostListingResponse>("request_required", "Request body is required.", ErrorType.Validation);
        }

        var requestedAmenities = request.AmenityIds?.Distinct().ToList() ?? [];
        if (requestedAmenities.Count > 0)
        {
            var validIds = await repository.GetExistingAmenityIdsAsync(requestedAmenities, cancellationToken);
            var unknown = requestedAmenities.Where(id => !validIds.Contains(id)).ToArray();
            if (unknown.Length > 0)
            {
                return Fail<HostListingResponse>(
                    "unknown_amenity_ids",
                    $"Unknown amenity IDs: {string.Join(", ", unknown)}.",
                    ErrorType.Validation);
            }
        }

        var now = clock.UtcNow;
        Listing listing;
        try
        {
            var address = new ListingAddress(
                request.Address?.Line1 ?? string.Empty,
                request.Address?.City ?? string.Empty,
                request.Address?.Region ?? string.Empty,
                request.Address?.Country ?? string.Empty,
                request.Address?.PostalCode ?? string.Empty);

            var houseRules = new HouseRules(
                request.HouseRules?.Smoking ?? false,
                request.HouseRules?.Pets ?? false,
                request.HouseRules?.Parties ?? false,
                request.HouseRules?.QuietHours);

            listing = Listing.Create(
                hostId,
                request.Title,
                request.Description,
                request.PropertyType,
                request.RoomType,
                request.MaxGuests,
                request.Bedrooms,
                request.Beds,
                request.Bathrooms,
                address,
                request.Location?.Lat ?? double.NaN,
                request.Location?.Lng ?? double.NaN,
                request.TimeZone,
                houseRules,
                request.CancellationPolicy,
                now);
        }
        catch (DomainException ex)
        {
            return Fail<HostListingResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (requestedAmenities.Count > 0)
        {
            listing.SetAmenities(requestedAmenities);
        }

        await repository.AddListingAsync(listing, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created draft listing {ListingId} ({Slug}) for host {HostId}", listing.Id, listing.Slug, hostId);
        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result<HostListingResponse>> UpdateListingAsync(
        Guid listingId,
        Guid hostId,
        CreateOrUpdateListingRequest request,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<HostListingResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<HostListingResponse>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        if (request.AmenityIds is not null)
        {
            var validIds = await repository.GetExistingAmenityIdsAsync(request.AmenityIds, cancellationToken);
            var unknown = request.AmenityIds.Where(id => !validIds.Contains(id)).ToArray();
            if (unknown.Length > 0)
            {
                return Fail<HostListingResponse>(
                    "unknown_amenity_ids",
                    $"Unknown amenity IDs: {string.Join(", ", unknown)}.",
                    ErrorType.Validation);
            }
        }

        var now = clock.UtcNow;
        try
        {
            var address = new ListingAddress(
                request.Address?.Line1 ?? string.Empty,
                request.Address?.City ?? string.Empty,
                request.Address?.Region ?? string.Empty,
                request.Address?.Country ?? string.Empty,
                request.Address?.PostalCode ?? string.Empty);

            var houseRules = new HouseRules(
                request.HouseRules?.Smoking ?? false,
                request.HouseRules?.Pets ?? false,
                request.HouseRules?.Parties ?? false,
                request.HouseRules?.QuietHours);

            listing.Update(
                request.Title,
                request.Description,
                request.PropertyType,
                request.RoomType,
                request.MaxGuests,
                request.Bedrooms,
                request.Beds,
                request.Bathrooms,
                address,
                request.Location?.Lat ?? double.NaN,
                request.Location?.Lng ?? double.NaN,
                request.TimeZone,
                houseRules,
                request.CancellationPolicy,
                now);
        }
        catch (DomainException ex)
        {
            return Fail<HostListingResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (request.AmenityIds is not null)
        {
            listing.SetAmenities(request.AmenityIds);
        }

        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        await publisher.Publish(
            new ListingUpdated(listing.Id, listing.HostId, listing.Title, listing.Slug, now),
            cancellationToken);

        logger.LogInformation("Updated listing {ListingId} for host {HostId}", listing.Id, hostId);
        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result<PagedResult<HostListingResponse>>> GetHostListingsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var (items, total) = await repository.GetByHostAsync(hostId, page, pageSize, cancellationToken);
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);

        return Result<PagedResult<HostListingResponse>>.Success(new PagedResult<HostListingResponse>(
            items.Select(MapHostListing).ToArray(),
            page,
            pageSize,
            total,
            totalPages));
    }

    public async Task<Result<HostListingResponse>> GetHostListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<HostListingResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<HostListingResponse>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result<IReadOnlyList<AmenityGroupResponse>>> GetAmenitiesAsync(
        CancellationToken cancellationToken = default)
    {
        if (amenitiesCache.TryGet(out var cached))
        {
            return Result<IReadOnlyList<AmenityGroupResponse>>.Success(cached);
        }

        var all = await repository.GetAllAmenitiesAsync(cancellationToken);
        var grouped = all
            .GroupBy(a => a.Category)
            .OrderBy(g => g.Key)
            .Select(g => new AmenityGroupResponse(
                g.Key.ToString().ToLowerInvariant(),
                g.Select(a => new AmenityDto(a.Id, a.Name, a.Slug, a.Category.ToString().ToLowerInvariant())).ToArray()))
            .ToArray();

        amenitiesCache.Set(grouped);
        return Result<IReadOnlyList<AmenityGroupResponse>>.Success(grouped);
    }

    public async Task<Result<IReadOnlyList<int>>> SetListingAmenitiesAsync(
        Guid listingId,
        Guid hostId,
        SetListingAmenitiesRequest request,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<IReadOnlyList<int>>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<IReadOnlyList<int>>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        var ids = request?.AmenityIds?.Distinct().ToArray() ?? [];
        var validIds = await repository.GetExistingAmenityIdsAsync(ids, cancellationToken);
        var unknown = ids.Where(id => !validIds.Contains(id)).ToArray();
        if (unknown.Length > 0)
        {
            return Fail<IReadOnlyList<int>>(
                "unknown_amenity_ids",
                $"Unknown amenity IDs: {string.Join(", ", unknown)}.",
                ErrorType.Validation);
        }

        listing.SetAmenities(ids);
        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        await publisher.Publish(
            new ListingUpdated(listing.Id, listing.HostId, listing.Title, listing.Slug, clock.UtcNow),
            cancellationToken);

        return Result<IReadOnlyList<int>>.Success(ids);
    }

    public async Task<Result<HostListingResponse>> PublishListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<HostListingResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<HostListingResponse>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        var photoCount = await photosProvider.GetPhotoCountAsync(listingId, cancellationToken);
        var pricing = await bookingInfoProvider.GetPricingAsync(listingId, cancellationToken);
        var hostSummary = await hostSummaryProvider.GetHostSummaryAsync(hostId, cancellationToken);

        var failures = listing.ValidatePublishChecklist(
            photoCount,
            pricing?.BasePrice,
            hostSummary?.HasPayoutMethod ?? false);

        if (failures.Count > 0)
        {
            return Result<HostListingResponse>.Failure(new Error(
                "publish_checklist_failed",
                "Listing cannot be published until all checklist requirements pass.",
                ErrorType.Validation,
                new Dictionary<string, object?>
                {
                    ["failed_rules"] = failures.Select(f => new { code = f.Code, message = f.Message }).ToArray()
                }));
        }

        var now = clock.UtcNow;
        listing.Publish(now);
        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        await publisher.Publish(
            new ListingPublished(listing.Id, listing.HostId, listing.Title, listing.Slug, now),
            cancellationToken);

        logger.LogInformation("Published listing {ListingId} ({Slug})", listing.Id, listing.Slug);
        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result<HostListingResponse>> UnpublishListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<HostListingResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.HostId != hostId)
        {
            return Fail<HostListingResponse>("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden);
        }

        var now = clock.UtcNow;
        listing.Unpublish(null, now);
        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        await publisher.Publish(
            new ListingUnpublished(listing.Id, listing.HostId, null, now),
            cancellationToken);

        logger.LogInformation("Host {HostId} unpublished listing {ListingId}", hostId, listing.Id);
        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result<HostListingResponse>> AdminForceUnpublishListingAsync(
        Guid listingId,
        Guid adminUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Fail<HostListingResponse>("reason_required", "A reason is required when force-unpublishing a listing.", ErrorType.Validation);
        }

        var listing = await repository.FindByIdAsync(listingId, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<HostListingResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        var trimmedReason = reason.Trim();
        listing.Unpublish(trimmedReason, now);
        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        await publisher.Publish(
            new ListingUnpublished(listing.Id, listing.HostId, trimmedReason, now),
            cancellationToken);

        logger.LogWarning(
            "Admin {AdminUserId} force-unpublished listing {ListingId} for reason: {Reason}",
            adminUserId,
            listing.Id,
            trimmedReason);

        return Result<HostListingResponse>.Success(MapHostListing(listing));
    }

    public async Task<Result> SoftDeleteListingAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: false, cancellationToken);
        if (listing is null)
        {
            return Result.Failure(new Error("listing_not_found", "Listing not found.", ErrorType.NotFound));
        }

        if (listing.HostId != hostId)
        {
            return Result.Failure(new Error("listing_owner_only", "You do not own this listing.", ErrorType.Forbidden));
        }

        if (await bookingInfoProvider.HasFutureBookingsAsync(listingId, cancellationToken))
        {
            return Result.Failure(new Error(
                "listing_has_future_bookings",
                "Cannot delete a listing while future bookings exist.",
                ErrorType.Conflict));
        }

        var now = clock.UtcNow;
        var wasPublished = listing.Status == ListingStatus.Published;
        listing.SoftDelete(now);
        await repository.SaveChangesAsync(cancellationToken);
        publicCache.InvalidateBySlug(listing.Slug);

        if (wasPublished)
        {
            await publisher.Publish(
                new ListingUnpublished(listing.Id, listing.HostId, "Listing deleted", now),
                cancellationToken);
        }

        logger.LogInformation("Host {HostId} soft-deleted listing {ListingId} (wasPublished={WasPublished})", hostId, listing.Id, wasPublished);
        return Result.Success();
    }

    public async Task<Result<PublicListingDetailsResponse>> GetPublicListingBySlugAsync(
        string slug,
        Guid? viewerUserId,
        bool viewerIsAdmin,
        CancellationToken cancellationToken = default)
    {
        PublicListingDetailsResponse? payload = null;
        var normalizedSlug = (slug ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalizedSlug))
        {
            return Fail<PublicListingDetailsResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        var listing = await repository.FindBySlugAsync(normalizedSlug, includeAmenities: true, cancellationToken);
        if (listing is null)
        {
            return Fail<PublicListingDetailsResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        var isOwnerOrAdmin = viewerIsAdmin || (viewerUserId.HasValue && listing.HostId == viewerUserId.Value);
        if (listing.Status != ListingStatus.Published && !isOwnerOrAdmin)
        {
            return Fail<PublicListingDetailsResponse>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (listing.Status == ListingStatus.Published && publicCache.TryGet(normalizedSlug, out var cached))
        {
            payload = cached;
        }
        else
        {
            var photos = await photosProvider.GetPhotosAsync(listing.Id, cancellationToken);
            var host = await hostSummaryProvider.GetHostSummaryAsync(listing.HostId, cancellationToken);
            var ratings = await ratingsProvider.GetRatingSummaryAsync(listing.Id, cancellationToken);
            var pricing = await bookingInfoProvider.GetPricingAsync(listing.Id, cancellationToken);
            var settings = await bookingInfoProvider.GetBookingSettingsAsync(listing.Id, cancellationToken);
            var (approxLat, approxLng) = ApproximateLocationCalculator.Obscure(listing.Id, listing.Latitude, listing.Longitude);

            var amenities = listing.Amenities
                .Where(la => la.Amenity is not null)
                .Select(la => new AmenityDto(
                    la.Amenity.Id,
                    la.Amenity.Name,
                    la.Amenity.Slug,
                    la.Amenity.Category.ToString().ToLowerInvariant()))
                .ToArray();

            payload = new PublicListingDetailsResponse(
                listing.Id,
                listing.Slug,
                listing.Title,
                listing.Description,
                listing.PropertyType,
                listing.RoomType,
                listing.MaxGuests,
                listing.Bedrooms,
                listing.Beds,
                listing.Bathrooms,
                listing.Address.City,
                listing.Address.Region,
                listing.Address.Country,
                new ListingLocationDto(approxLat, approxLng),
                listing.TimeZone,
                photos,
                amenities,
                new HouseRulesDto(
                    listing.HouseRules.Smoking,
                    listing.HouseRules.Pets,
                    listing.HouseRules.Parties,
                    listing.HouseRules.QuietHours),
                listing.CancellationPolicy,
                ListingConstants.GetCancellationPolicyText(listing.CancellationPolicy),
                host,
                ratings,
                pricing,
                settings,
                listing.Status.ToString().ToLowerInvariant(),
                IsWishlisted: false);

            if (listing.Status == ListingStatus.Published)
            {
                publicCache.Set(listing.Id, listing.Slug, payload);
            }
        }

        var isWishlisted = viewerUserId.HasValue
            && await repository.IsWishlistedAsync(viewerUserId.Value, listing.Id, cancellationToken);

        return Result<PublicListingDetailsResponse>.Success(payload with { IsWishlisted = isWishlisted });
    }

    public async Task<Result> AddToWishlistAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var listing = await repository.FindByIdAsync(listingId, includeAmenities: false, cancellationToken);
        if (listing is null || listing.Status != ListingStatus.Published)
        {
            return Result.Failure(new Error("listing_not_found", "Published listing not found.", ErrorType.NotFound));
        }

        var existing = await repository.FindWishlistItemAsync(userId, listingId, cancellationToken);
        if (existing is not null)
        {
            return Result.Success();
        }

        await repository.AddWishlistItemAsync(WishlistItem.Create(userId, listingId, clock.UtcNow), cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> RemoveFromWishlistAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var existing = await repository.FindWishlistItemAsync(userId, listingId, cancellationToken);
        if (existing is null)
        {
            return Result.Success();
        }

        repository.RemoveWishlistItem(existing);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<PagedResult<WishlistListingItemResponse>>> GetWishlistAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);

        var (rows, total) = await repository.GetWishlistAsync(userId, page, pageSize, cancellationToken);
        var items = new List<WishlistListingItemResponse>(rows.Count);

        foreach (var (wishItem, listing) in rows)
        {
            if (listing is null || listing.DeletedAt.HasValue || listing.Status != ListingStatus.Published)
            {
                items.Add(new WishlistListingItemResponse(
                    wishItem.ListingId,
                    listing?.Slug ?? string.Empty,
                    listing?.Title ?? "Unavailable listing",
                    listing?.Address.City ?? string.Empty,
                    listing?.Address.Country ?? string.Empty,
                    null,
                    null,
                    null,
                    Unavailable: true,
                    AvailabilityHint: "unavailable",
                    wishItem.CreatedAt));
                continue;
            }

            var photos = await photosProvider.GetPhotosAsync(listing.Id, cancellationToken);
            var cover = photos.FirstOrDefault(p => p.IsCover) ?? photos.FirstOrDefault();
            var pricing = await bookingInfoProvider.GetPricingAsync(listing.Id, cancellationToken);

            items.Add(new WishlistListingItemResponse(
                listing.Id,
                listing.Slug,
                listing.Title,
                listing.Address.City,
                listing.Address.Country,
                cover?.MediumUrl ?? cover?.OriginalUrl,
                pricing?.BasePrice,
                pricing?.Currency,
                Unavailable: false,
                AvailabilityHint: "available",
                wishItem.CreatedAt));
        }

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return Result<PagedResult<WishlistListingItemResponse>>.Success(
            new PagedResult<WishlistListingItemResponse>(items, page, pageSize, total, totalPages));
    }

    private static HostListingResponse MapHostListing(Listing listing) => new(
        listing.Id,
        listing.HostId,
        listing.Title,
        listing.Slug,
        listing.Description,
        listing.PropertyType,
        listing.RoomType,
        listing.MaxGuests,
        listing.Bedrooms,
        listing.Beds,
        listing.Bathrooms,
        new ListingAddressDto(
            listing.Address.Line1,
            listing.Address.City,
            listing.Address.Region,
            listing.Address.Country,
            listing.Address.PostalCode),
        new ListingLocationDto(listing.Latitude, listing.Longitude),
        listing.TimeZone,
        listing.Amenities.Select(a => a.AmenityId).OrderBy(id => id).ToArray(),
        new HouseRulesDto(
            listing.HouseRules.Smoking,
            listing.HouseRules.Pets,
            listing.HouseRules.Parties,
            listing.HouseRules.QuietHours),
        listing.CancellationPolicy,
        listing.Status.ToString().ToLowerInvariant(),
        listing.UnpublishedReason,
        listing.CreatedAt,
        listing.UpdatedAt,
        listing.PublishedAt);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
