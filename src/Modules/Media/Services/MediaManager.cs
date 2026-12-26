using MediatR;
using Microsoft.Extensions.Logging;
using StayFlow.Modules.Media.Contracts;
using StayFlow.Modules.Media.Data;
using StayFlow.Modules.Media.Domain;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Media.Services;

public sealed class MediaManager(
    IMediaRepository repository,
    IObjectStorage storage,
    IFileValidator validator,
    IImageProcessor imageProcessor,
    IListingMediaGuard listingGuard,
    IPublisher publisher,
    IClock clock,
    ILogger<MediaManager> logger) : IMediaApi
{
    public async Task<Result<ImageResponse>> AddImageAsync(
        Guid ownerId,
        string kind,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ImageKind>(kind, ignoreCase: true, out var parsedKind))
        {
            return Fail<ImageResponse>("image_kind_invalid", "Unknown image kind.", ErrorType.Validation);
        }

        var createdImage = await CreateAndStoreImageAsync(ownerId, parsedKind, fileName, contentType, content, cancellationToken);
        if (!createdImage.IsSuccess)
        {
            return Fail<ImageResponse>(createdImage.Error!);
        }

        var image = createdImage.Value;
        await repository.AddImageAsync(image, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        await PublishEventsAsync(image, cancellationToken);

        return Result<ImageResponse>.Success(await MapImageResponseAsync(image, cancellationToken));
    }

    public async Task<Result<ListingPhotoResponse>> AddListingPhotoAsync(
        Guid listingId,
        Guid hostId,
        string fileName,
        string contentType,
        byte[] content,
        string? caption = null,
        CancellationToken cancellationToken = default)
    {
        var guardResult = await EnsureListingOwnerAsync(listingId, hostId, cancellationToken);
        if (!guardResult.IsSuccess)
        {
            return Fail<ListingPhotoResponse>(guardResult.Error!);
        }

        var currentCount = await repository.CountListingPhotosAsync(listingId, cancellationToken);
        if (currentCount >= MediaLimits.MaxPhotosPerListing)
        {
            return Fail<ListingPhotoResponse>(
                "too_many_listing_photos",
                $"A listing cannot have more than {MediaLimits.MaxPhotosPerListing} photos.",
                ErrorType.Conflict);
        }

        var createdImage = await CreateAndStoreImageAsync(
            hostId,
            ImageKind.ListingPhoto,
            fileName,
            contentType,
            content,
            cancellationToken);
        if (!createdImage.IsSuccess)
        {
            return Fail<ListingPhotoResponse>(createdImage.Error!);
        }

        var image = createdImage.Value;
        ListingPhoto photo;
        try
        {
            photo = ListingPhoto.Create(
                listingId,
                hostId,
                image.Id,
                sortOrder: currentCount,
                caption,
                clock.UtcNow);
        }
        catch (DomainException ex)
        {
            return Fail<ListingPhotoResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        await repository.AddImageAsync(image, cancellationToken);
        await repository.AddListingPhotoAsync(photo, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        await PublishEventsAsync(image, cancellationToken);

        logger.LogInformation(
            "Added listing photo {PhotoId} (sort_order={SortOrder}) to listing {ListingId}",
            photo.Id,
            photo.SortOrder,
            listingId);

        return Result<ListingPhotoResponse>.Success(await MapListingPhotoAsync(photo, image, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<ListingPhotoResponse>>> ReorderListingPhotosAsync(
        Guid listingId,
        Guid hostId,
        ReorderListingPhotosRequest request,
        CancellationToken cancellationToken = default)
    {
        var guardResult = await EnsureListingOwnerAsync(listingId, hostId, cancellationToken);
        if (!guardResult.IsSuccess)
        {
            return Fail<IReadOnlyList<ListingPhotoResponse>>(guardResult.Error!);
        }

        if (request?.PhotoIds is null)
        {
            return Fail<IReadOnlyList<ListingPhotoResponse>>("photo_ids_required", "photo_ids is required.", ErrorType.Validation);
        }

        var photos = await repository.GetListingPhotosAsync(listingId, cancellationToken);
        var requestedIds = request.PhotoIds;

        if (requestedIds.Count != photos.Count ||
            requestedIds.Distinct().Count() != requestedIds.Count ||
            !photos.Select(p => p.Id).OrderBy(id => id).SequenceEqual(requestedIds.OrderBy(id => id)))
        {
            return Fail<IReadOnlyList<ListingPhotoResponse>>(
                "photo_order_mismatch",
                "photo_ids must contain the complete, unique set of photo IDs belonging to the listing.",
                ErrorType.Validation);
        }

        var byId = photos.ToDictionary(p => p.Id);
        var now = clock.UtcNow;
        for (var i = 0; i < requestedIds.Count; i++)
        {
            byId[requestedIds[i]].UpdateSortOrder(i, now);
        }

        await repository.SaveChangesAsync(cancellationToken);

        var reordered = requestedIds.Select(id => byId[id]).ToList();
        var responses = new List<ListingPhotoResponse>(reordered.Count);
        foreach (var photo in reordered)
        {
            responses.Add(await MapListingPhotoAsync(photo, photo.ImageAsset, cancellationToken));
        }

        logger.LogInformation("Reordered {Count} photos for listing {ListingId}", reordered.Count, listingId);
        return Result<IReadOnlyList<ListingPhotoResponse>>.Success(responses);
    }

    public async Task<Result<ListingPhotoResponse>> UpdateListingPhotoAsync(
        Guid listingId,
        Guid photoId,
        Guid hostId,
        UpdateListingPhotoRequest request,
        CancellationToken cancellationToken = default)
    {
        var guardResult = await EnsureListingOwnerAsync(listingId, hostId, cancellationToken);
        if (!guardResult.IsSuccess)
        {
            return Fail<ListingPhotoResponse>(guardResult.Error!);
        }

        var photos = (await repository.GetListingPhotosAsync(listingId, cancellationToken)).ToList();
        var target = photos.FirstOrDefault(p => p.Id == photoId);
        if (target is null)
        {
            return Fail<ListingPhotoResponse>("photo_not_found", "Listing photo not found.", ErrorType.NotFound);
        }

        var now = clock.UtcNow;
        try
        {
            target.UpdateCaption(request.Caption, now);
        }
        catch (DomainException ex)
        {
            return Fail<ListingPhotoResponse>("validation_failed", ex.Message, ErrorType.Validation);
        }

        if (request.IsCover == true && target.SortOrder != 0)
        {
            photos.Remove(target);
            photos.Insert(0, target);
            for (var i = 0; i < photos.Count; i++)
            {
                photos[i].UpdateSortOrder(i, now);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result<ListingPhotoResponse>.Success(await MapListingPhotoAsync(target, target.ImageAsset, cancellationToken));
    }

    public async Task<Result> DeleteListingPhotoAsync(
        Guid listingId,
        Guid photoId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var guardResult = await EnsureListingOwnerAsync(listingId, hostId, cancellationToken);
        if (!guardResult.IsSuccess)
        {
            return Result.Failure(guardResult.Error!);
        }

        var status = guardResult.Value;
        var photos = (await repository.GetListingPhotosAsync(listingId, cancellationToken)).ToList();
        var target = photos.FirstOrDefault(p => p.Id == photoId);
        if (target is null)
        {
            return Result.Failure(new Error("photo_not_found", "Listing photo not found.", ErrorType.NotFound));
        }

        if (status.IsPublished && photos.Count - 1 < MediaLimits.MinPublishedListingPhotos)
        {
            return Result.Failure(new Error(
                "cannot_delete_below_minimum_photos",
                $"Published listings must have at least {MediaLimits.MinPublishedListingPhotos} photos. Unpublish the listing first.",
                ErrorType.Conflict));
        }

        var keysToDelete = new List<string> { target.ImageAsset.OriginalObjectKey };
        keysToDelete.AddRange(target.ImageAsset.Variants.Select(v => v.ObjectKey));

        photos.Remove(target);
        repository.RemoveListingPhoto(target);
        repository.RemoveImage(target.ImageAsset);

        var now = clock.UtcNow;
        for (var i = 0; i < photos.Count; i++)
        {
            photos[i].UpdateSortOrder(i, now);
        }

        await repository.SaveChangesAsync(cancellationToken);

        foreach (var key in keysToDelete)
        {
            await storage.DeleteAsync(key, cancellationToken);
        }

        logger.LogInformation("Deleted listing photo {PhotoId} from listing {ListingId}", photoId, listingId);
        return Result.Success();
    }

    public async Task<IReadOnlyList<ListingPhotoResponse>> GetListingPhotosAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var photos = await repository.GetListingPhotosAsync(listingId, cancellationToken);
        var responses = new List<ListingPhotoResponse>(photos.Count);
        foreach (var photo in photos)
        {
            responses.Add(await MapListingPhotoAsync(photo, photo.ImageAsset, cancellationToken));
        }
        return responses;
    }

    public Task<int> GetListingPhotoCountAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        repository.CountListingPhotosAsync(listingId, cancellationToken);

    private async Task<Result<ListingMediaStatus>> EnsureListingOwnerAsync(
        Guid listingId,
        Guid hostId,
        CancellationToken cancellationToken)
    {
        var status = await listingGuard.GetStatusAsync(listingId, hostId, cancellationToken);
        if (!status.Exists)
        {
            return Fail<ListingMediaStatus>("listing_not_found", "Listing not found.", ErrorType.NotFound);
        }

        if (!status.IsOwner)
        {
            return Fail<ListingMediaStatus>("listing_owner_only", "Only the listing owner can manage photos.", ErrorType.Forbidden);
        }

        return Result<ListingMediaStatus>.Success(status);
    }

    private async Task<Result<ImageAsset>> CreateAndStoreImageAsync(
        Guid ownerId,
        ImageKind kind,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var validation = validator.ValidateImage(contentType, content.Length, content);
        if (!validation.IsSuccess)
        {
            return Fail<ImageAsset>(validation.Error!);
        }

        var created = ImageAsset.Create(ownerId, kind, fileName, contentType, content.Length, clock.UtcNow);
        if (!created.IsSuccess)
        {
            return Fail<ImageAsset>(created.Error!);
        }

        var image = created.Value;
        await storage.PutAsync(image.OriginalObjectKey, content, contentType, cancellationToken);

        var processed = await imageProcessor.CreateVariantsAsync(content, cancellationToken);
        var variants = new List<ImageVariant>(processed.Count);
        foreach (var variant in processed)
        {
            var key = $"images/{kind.ToString().ToLowerInvariant()}/{image.Id}/{variant.Label}.jpg";
            await storage.PutAsync(key, variant.Content, variant.ContentType, cancellationToken);
            variants.Add(ImageVariant.Create(image.Id, variant.Label, variant.Width, variant.Height, key));
        }

        image.SetVariants(variants);
        return Result<ImageAsset>.Success(image);
    }

    private async Task<ImageResponse> MapImageResponseAsync(ImageAsset image, CancellationToken cancellationToken)
    {
        var variantResponses = await MapVariantsAsync(image, cancellationToken);
        var originalUrl = await storage.CreateReadUrlAsync(image.OriginalObjectKey, MediaLimits.ReadUrlTtl, cancellationToken);
        return new ImageResponse(image.Id, image.Kind.ToString(), originalUrl, variantResponses, image.CreatedAt);
    }

    private async Task<ListingPhotoResponse> MapListingPhotoAsync(
        ListingPhoto photo,
        ImageAsset asset,
        CancellationToken cancellationToken)
    {
        var variantResponses = await MapVariantsAsync(asset, cancellationToken);
        var originalUrl = await storage.CreateReadUrlAsync(asset.OriginalObjectKey, MediaLimits.ReadUrlTtl, cancellationToken);
        return new ListingPhotoResponse(
            photo.Id,
            photo.ListingId,
            photo.SortOrder,
            photo.IsCover,
            photo.Caption,
            originalUrl,
            variantResponses,
            photo.CreatedAt);
    }

    private async Task<IReadOnlyList<ImageVariantResponse>> MapVariantsAsync(
        ImageAsset image,
        CancellationToken cancellationToken)
    {
        var variantResponses = new List<ImageVariantResponse>(image.Variants.Count);
        foreach (var variant in image.Variants)
        {
            var url = await storage.CreateReadUrlAsync(variant.ObjectKey, MediaLimits.ReadUrlTtl, cancellationToken);
            variantResponses.Add(new ImageVariantResponse(variant.Label, url, variant.Width, variant.Height));
        }

        return variantResponses;
    }

    private async Task PublishEventsAsync(AggregateRoot<Guid> aggregate, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in aggregate.DomainEvents.ToList())
        {
            if (domainEvent is INotification notification)
            {
                await publisher.Publish(notification, cancellationToken);
            }
        }

        aggregate.ClearDomainEvents();
    }

    private static Result<T> Fail<T>(Error error) => Result<T>.Failure(error);

    private static Result<T> Fail<T>(string code, string description, ErrorType type) =>
        Result<T>.Failure(new Error(code, description, type));
}
