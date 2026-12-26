namespace StayFlow.Modules.Media.Domain;

public static class MediaLimits
{
    public const long MaxImageSizeBytes = 10L * 1024 * 1024; // 10 MB
    public const int MaxPhotosPerListing = 30;
    public const int MinPublishedListingPhotos = 5;

    public static readonly TimeSpan ReadUrlTtl = TimeSpan.FromHours(1);

    public static readonly string[] AllowedImageContentTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];
}
