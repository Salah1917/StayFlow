using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Media.Domain;

/// <summary>
/// Associates an uploaded <see cref="ImageAsset"/> with a listing, tracking
/// display order and optional caption. The photo with <c>SortOrder == 0</c> is the cover photo.
/// </summary>
public sealed class ListingPhoto : Entity<Guid>
{
    public const int MaxCaptionLength = 500;

    private ListingPhoto()
    {
    }

    private ListingPhoto(
        Guid id,
        Guid listingId,
        Guid hostId,
        Guid imageAssetId,
        int sortOrder,
        string? caption,
        DateTimeOffset createdAt)
        : base(id)
    {
        ListingId = listingId;
        HostId = hostId;
        ImageAssetId = imageAssetId;
        SortOrder = sortOrder;
        Caption = caption;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid ListingId { get; private set; }

    public Guid HostId { get; private set; }

    public Guid ImageAssetId { get; private set; }

    public ImageAsset ImageAsset { get; private set; } = null!;

    public int SortOrder { get; private set; }

    public string? Caption { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsCover => SortOrder == 0;

    public static ListingPhoto Create(
        Guid listingId,
        Guid hostId,
        Guid imageAssetId,
        int sortOrder,
        string? caption,
        DateTimeOffset now)
    {
        if (listingId == Guid.Empty)
        {
            throw new DomainException("Listing ID is required.");
        }

        if (hostId == Guid.Empty)
        {
            throw new DomainException("Host ID is required.");
        }

        if (imageAssetId == Guid.Empty)
        {
            throw new DomainException("Image asset ID is required.");
        }

        var normalizedCaption = NormalizeCaption(caption);
        return new ListingPhoto(Guid.NewGuid(), listingId, hostId, imageAssetId, Math.Max(0, sortOrder), normalizedCaption, now);
    }

    public void UpdateSortOrder(int sortOrder, DateTimeOffset now)
    {
        SortOrder = Math.Max(0, sortOrder);
        UpdatedAt = now;
    }

    public void UpdateCaption(string? caption, DateTimeOffset now)
    {
        Caption = NormalizeCaption(caption);
        UpdatedAt = now;
    }

    private static string? NormalizeCaption(string? caption)
    {
        if (caption is null)
        {
            return null;
        }

        var trimmed = caption.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > MaxCaptionLength)
        {
            throw new DomainException($"Caption cannot exceed {MaxCaptionLength} characters.");
        }

        return trimmed;
    }
}
