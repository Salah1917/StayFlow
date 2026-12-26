using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;
using StayFlow.Modules.Media.Contracts;
using StayFlow.Modules.Media.Data;
using StayFlow.Modules.Media.Domain;
using StayFlow.Modules.Media.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Media;

public sealed class MediaModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FileValidator_rejects_spoofed_magic_bytes_and_oversized_images()
    {
        var validator = new FileValidator();
        var fakeBytes = Encoding.UTF8.GetBytes("not-a-real-jpeg-file");

        var spoofed = validator.ValidateImage("image/jpeg", fakeBytes.Length, fakeBytes);
        Assert.False(spoofed.IsSuccess);
        Assert.Equal(ErrorType.Validation, spoofed.Error!.Type);
        Assert.Equal("image_magic_bytes_invalid", spoofed.Error.Code);

        var oversized = validator.ValidateImage("image/jpeg", MediaLimits.MaxImageSizeBytes + 1, [0xFF, 0xD8, 0xFF]);
        Assert.False(oversized.IsSuccess);
        Assert.Equal(ErrorType.PayloadTooLarge, oversized.Error!.Type);
    }

    [Fact]
    public async Task SkiaImageProcessor_generates_400_1024_1920_variants_and_strips_exif_gps_metadata()
    {
        var jpegWithExif = CreateJpegWithExifMarker(2400, 1600);
        Assert.True(ContainsExifApp1Marker(jpegWithExif));

        var processor = new SkiaImageProcessor();
        var variants = await processor.CreateVariantsAsync(jpegWithExif);

        Assert.Equal(3, variants.Count);
        Assert.Equal(["thumbnail", "medium", "large"], variants.Select(v => v.Label).ToArray());
        Assert.Equal(400, variants[0].Width);
        Assert.Equal(1024, variants[1].Width);
        Assert.Equal(1920, variants[2].Width);

        foreach (var variant in variants)
        {
            Assert.Equal("image/jpeg", variant.ContentType);
            Assert.False(ContainsExifApp1Marker(variant.Content), $"Variant {variant.Label} still contained EXIF APP1 marker!");
        }
    }

    [Fact]
    public async Task ListingPhotos_enforces_30_photo_cap_reordering_and_5_photo_minimum_when_published()
    {
        var guard = Substitute.For<IListingMediaGuard>();
        var listingId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var isPublished = false;

        guard.GetStatusAsync(listingId, hostId, Arg.Any<CancellationToken>())
            .Returns(_ => new ListingMediaStatus(Exists: true, IsOwner: true, IsPublished: isPublished));

        var (manager, storage, _) = CreateManager(guard);
        var sampleJpeg = CreateJpegWithExifMarker(800, 600);

        // Upload 30 photos -> all succeed; first is cover
        var photoIds = new List<Guid>();
        for (var i = 0; i < MediaLimits.MaxPhotosPerListing; i++)
        {
            var res = await manager.AddListingPhotoAsync(listingId, hostId, $"photo_{i}.jpg", "image/jpeg", sampleJpeg, $"Caption {i}");
            Assert.True(res.IsSuccess);
            Assert.Equal(i == 0, res.Value.IsCover);
            Assert.Equal(i, res.Value.SortOrder);
            photoIds.Add(res.Value.Id);
        }

        // 31st photo -> 409 Conflict
        var overflow = await manager.AddListingPhotoAsync(listingId, hostId, "photo_31.jpg", "image/jpeg", sampleJpeg);
        Assert.False(overflow.IsSuccess);
        Assert.Equal(ErrorType.Conflict, overflow.Error!.Type);
        Assert.Equal("too_many_listing_photos", overflow.Error.Code);

        // Reorder with incomplete ID list -> 422
        var badReorder = await manager.ReorderListingPhotosAsync(
            listingId,
            hostId,
            new ReorderListingPhotosRequest(photoIds.Take(5).ToArray()));
        Assert.False(badReorder.IsSuccess);
        Assert.Equal(ErrorType.Validation, badReorder.Error!.Type);

        // Reorder reversing first two -> second photo becomes cover
        var reversed = new List<Guid>(photoIds);
        (reversed[0], reversed[1]) = (reversed[1], reversed[0]);
        var reorderResult = await manager.ReorderListingPhotosAsync(listingId, hostId, new ReorderListingPhotosRequest(reversed));
        Assert.True(reorderResult.IsSuccess);
        Assert.Equal(reversed[0], reorderResult.Value[0].Id);
        Assert.True(reorderResult.Value[0].IsCover);

        // Delete down to 5 photos while unpublished
        for (var i = 0; i < 25; i++)
        {
            var del = await manager.DeleteListingPhotoAsync(listingId, photoIds[i], hostId);
            Assert.True(del.IsSuccess);
        }
        Assert.Equal(5, await manager.GetListingPhotoCountAsync(listingId));

        // Now mark listing as published -> deleting below 5 returns 409 Conflict
        isPublished = true;
        var remaining = await manager.GetListingPhotosAsync(listingId);
        var blockedDelete = await manager.DeleteListingPhotoAsync(listingId, remaining[0].Id, hostId);
        Assert.False(blockedDelete.IsSuccess);
        Assert.Equal(ErrorType.Conflict, blockedDelete.Error!.Type);
        Assert.Equal("cannot_delete_below_minimum_photos", blockedDelete.Error.Code);
    }

    private static (MediaManager Manager, InMemoryObjectStorage Storage, MediaDbContext Db) CreateManager(
        IListingMediaGuard guard)
    {
        var dbOptions = new DbContextOptionsBuilder<MediaDbContext>()
            .UseInMemoryDatabase($"MediaUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new MediaDbContext(dbOptions);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var storage = new InMemoryObjectStorage(clock);
        var manager = new MediaManager(
            new MediaRepository(db),
            storage,
            new FileValidator(),
            new SkiaImageProcessor(),
            guard,
            Substitute.For<IPublisher>(),
            clock,
            NullLogger<MediaManager>.Instance);

        return (manager, storage, db);
    }

    private static byte[] CreateJpegWithExifMarker(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.CornflowerBlue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        var raw = encoded.ToArray();

        // Insert synthetic APP1 EXIF GPS segment right after SOI (0xFF 0xD8)
        byte[] exifPayload = [.. Encoding.ASCII.GetBytes("Exif\0\0GPS_LAT_30_0444_LNG_31_2357")];
        var segmentLength = (ushort)(exifPayload.Length + 2);
        var output = new MemoryStream(raw.Length + segmentLength + 2);
        output.Write(raw, 0, 2); // SOI
        output.WriteByte(0xFF);
        output.WriteByte(0xE1); // APP1
        output.WriteByte((byte)(segmentLength >> 8));
        output.WriteByte((byte)(segmentLength & 0xFF));
        output.Write(exifPayload, 0, exifPayload.Length);
        output.Write(raw, 2, raw.Length - 2);
        return output.ToArray();
    }

    private static bool ContainsExifApp1Marker(byte[] jpegBytes)
    {
        for (var i = 0; i < jpegBytes.Length - 8; i++)
        {
            if (jpegBytes[i] == 0xFF && jpegBytes[i + 1] == 0xE1)
            {
                return true;
            }
        }
        return false;
    }
}
