using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Modules.Reviews.Contracts;
using StayFlow.Modules.Reviews.Data;
using StayFlow.Modules.Reviews.Domain;
using StayFlow.Modules.Reviews.Services;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Reviews;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Reviews;

public sealed class ReviewsModuleTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Double_blind_reviews_remain_hidden_until_both_submit_and_update_aggregates_on_publish()
    {
        var bookingId = Guid.NewGuid();
        var listingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var completedAt = BaseNow.AddDays(-2);

        var bookingSeam = Substitute.For<IBookingReviewSeam>();
        bookingSeam.GetForReviewAsync(bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingReviewContext(bookingId, listingId, guestId, hostId, new DateOnly(2026, 12, 24), completedAt, IsCompleted: true));

        var (manager, _, publisher, _) = CreateManager(bookingSeam);

        // 1. Guest submits review -> stored as 'submitted' (hidden from public)
        var guestSubmit = await manager.SubmitReviewAsync(
            bookingId,
            guestId,
            new SubmitReviewRequest(
                new ReviewRatingsDto(5, 5, 4, 5, 5, 5, 4),
                "Great apartment!",
                "Squeaky door"));
        Assert.True(guestSubmit.IsSuccess);
        Assert.Equal("submitted", guestSubmit.Value.Status);

        // Public listing reviews still empty
        var beforeSecond = await manager.GetListingReviewsAsync(listingId, 1, 20);
        Assert.Empty(beforeSecond.Value.Reviews.Items);
        Assert.Equal(0, beforeSecond.Value.Summary.ReviewCount);

        // Guest cannot review twice -> 409
        var duplicate = await manager.SubmitReviewAsync(
            bookingId,
            guestId,
            new SubmitReviewRequest(new ReviewRatingsDto(5, 5, 5, 5, 5, 5, 5), "Again", null));
        Assert.False(duplicate.IsSuccess);
        Assert.Equal(ErrorType.Conflict, duplicate.Error!.Type);

        // 2. Host submits review -> BOTH reviews publish at once and aggregates update
        var hostSubmit = await manager.SubmitReviewAsync(
            bookingId,
            hostId,
            new SubmitReviewRequest(new ReviewRatingsDto(5, null, null, null, null, null, null), "Wonderful guest!", null));
        Assert.True(hostSubmit.IsSuccess);
        Assert.Equal("published", hostSubmit.Value.Status);

        await publisher.Received(2).Publish(Arg.Any<ReviewPublished>(), Arg.Any<CancellationToken>());

        var afterBoth = await manager.GetListingReviewsAsync(listingId, 1, 20);
        var publishedGuestReview = Assert.Single(afterBoth.Value.Reviews.Items);
        Assert.Equal(5, publishedGuestReview.OverallRating);
        Assert.Equal(1, afterBoth.Value.Summary.ReviewCount);
        Assert.Equal(5.0m, afterBoth.Value.Summary.AvgRating);
        Assert.Equal(4.0m, afterBoth.Value.Summary.Accuracy);
        Assert.Equal(1, afterBoth.Value.Distribution[5]);

        // Host can respond once; second response fails with 409
        var respond1 = await manager.AddHostResponseAsync(publishedGuestReview.Id, hostId, new HostReviewResponseRequest("Thank you!"));
        Assert.True(respond1.IsSuccess);
        var respond2 = await manager.AddHostResponseAsync(publishedGuestReview.Id, hostId, new HostReviewResponseRequest("Again"));
        Assert.False(respond2.IsSuccess);
        Assert.Equal(ErrorType.Conflict, respond2.Error!.Type);

        // Admin hides review -> aggregates recompute back to 0
        var moderated = await manager.ModerateReviewAsync(publishedGuestReview.Id, Guid.NewGuid(), new ModerateReviewStatusRequest("hidden", "spam"));
        Assert.True(moderated.IsSuccess);
        var afterHide = await manager.GetListingReviewsAsync(listingId, 1, 20);
        Assert.Empty(afterHide.Value.Reviews.Items);
        Assert.Equal(0, afterHide.Value.Summary.ReviewCount);
    }

    [Fact]
    public async Task Single_sided_review_auto_publishes_after_14_days_and_rejects_expired_submissions()
    {
        var bookingId = Guid.NewGuid();
        var listingId = Guid.NewGuid();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        var completedAt = BaseNow.AddDays(-13);

        var bookingSeam = Substitute.For<IBookingReviewSeam>();
        bookingSeam.GetForReviewAsync(bookingId, Arg.Any<CancellationToken>())
            .Returns(new BookingReviewContext(bookingId, listingId, guestId, hostId, new DateOnly(2026, 12, 13), completedAt, IsCompleted: true));

        var (manager, _, publisher, clock) = CreateManager(bookingSeam);

        // Guest submits on day 13
        var sub = await manager.SubmitReviewAsync(
            bookingId, guestId,
            new SubmitReviewRequest(new ReviewRatingsDto(4, 4, 4, 4, 4, 4, 4), "Nice place", null));
        Assert.True(sub.IsSuccess);
        Assert.Equal("submitted", sub.Value.Status);

        // Advance past day 14: host can no longer submit, and daily job publishes guest review
        clock.UtcNow.Returns(completedAt.AddDays(15));

        var lateHost = await manager.SubmitReviewAsync(
            bookingId, hostId,
            new SubmitReviewRequest(new ReviewRatingsDto(5, null, null, null, null, null, null), "Late", null));
        Assert.False(lateHost.IsSuccess);
        Assert.Equal(ErrorType.Validation, lateHost.Error!.Type);
        Assert.Equal("review_window_closed", lateHost.Error.Code);

        var publishedCount = await manager.PublishExpiredDoubleBlindReviewsAsync();
        Assert.Equal(1, publishedCount);
        await publisher.Received(1).Publish(Arg.Is<ReviewPublished>(r => r.ListingId == listingId), Arg.Any<CancellationToken>());

        var list = await manager.GetListingReviewsAsync(listingId, 1, 20);
        Assert.Single(list.Value.Reviews.Items);
        Assert.Equal(4.0m, list.Value.Summary.AvgRating);
    }

    private static (ReviewsManager Manager, ReviewsDbContext Db, IPublisher Publisher, IClock Clock)
        CreateManager(IBookingReviewSeam bookingSeam)
    {
        var options = new DbContextOptionsBuilder<ReviewsDbContext>()
            .UseInMemoryDatabase($"ReviewsUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new ReviewsDbContext(options);
        var publisher = Substitute.For<IPublisher>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var manager = new ReviewsManager(
            db,
            bookingSeam,
            publisher,
            clock,
            NullLogger<ReviewsManager>.Instance);

        return (manager, db, publisher, clock);
    }
}
