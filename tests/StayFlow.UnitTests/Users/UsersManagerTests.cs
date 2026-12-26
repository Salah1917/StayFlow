using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StayFlow.Modules.Users.Contracts;
using StayFlow.Modules.Users.Data;
using StayFlow.Modules.Users.Domain;
using StayFlow.Modules.Users.Handlers;
using StayFlow.Modules.Users.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Payments;
using StayFlow.SharedKernel.Time;
using StayFlow.SharedKernel.Users;

namespace StayFlow.UnitTests.Users;

public sealed class UsersManagerTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UpdateMyProfileAsync_rejects_email_and_invalidates_30s_me_cache()
    {
        var (manager, db, _, _, _, _) = CreateManager();
        var userId = Guid.NewGuid();
        db.Profiles.Add(UserProfile.Register(userId, "guest@example.com", "Jane Doe", [UserRoles.Guest], BaseNow));
        await db.SaveChangesAsync();

        // Populate 30s cache
        var first = await manager.GetMyProfileAsync(userId);
        Assert.True(first.IsSuccess);
        Assert.Equal("Jane Doe", first.Value.FullName);

        // Email change rejected with 422
        var emailReject = await manager.UpdateMyProfileAsync(userId, new UpdateProfileRequest { Email = "other@example.com" });
        Assert.False(emailReject.IsSuccess);
        Assert.Equal(ErrorType.Validation, emailReject.Error!.Type);
        Assert.Equal("email_not_updateable", emailReject.Error.Code);

        // Valid update invalidates cache
        var updated = await manager.UpdateMyProfileAsync(
            userId,
            new UpdateProfileRequest { Phone = "+201001112233", AvatarUrl = "https://cdn.local/jane.jpg" });
        Assert.True(updated.IsSuccess);

        var after = await manager.GetMyProfileAsync(userId);
        Assert.Equal("+201001112233", after.Value.Phone);
        Assert.Equal("https://cdn.local/jane.jpg", after.Value.AvatarUrl);
    }

    [Fact]
    public async Task GetHostAsync_returns_first_name_only_and_hides_pii_and_non_hosts()
    {
        var (manager, db, _, _, _, _) = CreateManager();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();

        db.Profiles.Add(UserProfile.Register(guestId, "guest@example.com", "Only Guest", [UserRoles.Guest], BaseNow));
        var hostProfile = UserProfile.Register(hostId, "secret@example.com", "Sarah Connor", [UserRoles.Guest, UserRoles.Host], BaseNow);
        hostProfile.UpdateProfile(null, "+15551234567", "https://cdn.local/sarah.jpg", null, BaseNow);
        db.Profiles.Add(hostProfile);

        var hp = HostProfile.Create(hostId, BaseNow);
        hp.Update("Superhost in Cairo", ["en", "ar"], "within_hours", "Architect", "Cairo", BaseNow);
        db.HostProfiles.Add(hp);
        await db.SaveChangesAsync();

        // Non-host returns 404
        var nonHost = await manager.GetHostAsync(guestId);
        Assert.False(nonHost.IsSuccess);
        Assert.Equal(ErrorType.NotFound, nonHost.Error!.Type);

        // Host returns first name only + no email/phone properties
        var host = await manager.GetHostAsync(hostId);
        Assert.True(host.IsSuccess);
        Assert.Equal("Sarah", host.Value.FirstName);
        Assert.Equal(["en", "ar"], host.Value.Languages);
        Assert.Equal("within_hours", host.Value.ResponseTimeHint);
    }

    [Fact]
    public async Task UpdateMyHostProfile_and_PayoutMethod_require_host_role_and_mask_raw_numbers()
    {
        var (manager, db, _, _, _, _) = CreateManager();
        var guestId = Guid.NewGuid();
        var hostId = Guid.NewGuid();

        db.Profiles.Add(UserProfile.Register(guestId, "g@example.com", "Guest One", [UserRoles.Guest], BaseNow));
        db.Profiles.Add(UserProfile.Register(hostId, "h@example.com", "Host One", [UserRoles.Guest, UserRoles.Host], BaseNow));
        await db.SaveChangesAsync();

        var forbidden = await manager.UpdateMyHostProfileAsync(guestId, new UpdateHostProfileRequest { About = "Hi" });
        Assert.False(forbidden.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, forbidden.Error!.Type);

        // Reject raw digits in payout token
        var rawReject = await manager.UpdateMyPayoutMethodAsync(
            hostId,
            new UpdatePayoutMethodRequest("1234567890123456", "Bank 3456"));
        Assert.False(rawReject.IsSuccess);
        Assert.Equal(ErrorType.Validation, rawReject.Error!.Type);

        // Accept tokenized reference
        var validPayout = await manager.UpdateMyPayoutMethodAsync(
            hostId,
            new UpdatePayoutMethodRequest("tok_payout_masked_3456", "Bank •••• 3456"));
        Assert.True(validPayout.IsSuccess);
        Assert.True(validPayout.Value.HasPayoutMethod);
        Assert.True(await manager.HasHostPayoutMethodAsync(hostId));

        // FakePayoutProvider succeeds with token
        var payoutProvider = new FakePayoutProvider(NullLogger<FakePayoutProvider>.Instance);
        var payoutResult = await payoutProvider.PayoutAsync(new PayoutRequest(hostId, 15000, "USD", "tok_payout_masked_3456", "idem-1"));
        Assert.True(payoutResult.Succeeded);
        Assert.StartsWith("fake_po_", payoutResult.ExternalTransferId);
    }

    [Fact]
    public async Task Verification_and_admin_ban_update_profile_log_audit_and_publish_events()
    {
        var (manager, db, accountMgr, publisher, _, _) = CreateManager();
        var userId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        db.Profiles.Add(UserProfile.Register(userId, "u@example.com", "User Verify", [UserRoles.Guest], BaseNow));
        await db.SaveChangesAsync();

        var submitted = await manager.SubmitVerificationAsync(userId, new SubmitVerificationRequest("passport", "PASS-999"));
        Assert.True(submitted.IsSuccess);
        Assert.Equal("pending", submitted.Value.Status);

        var approved = await manager.DecideVerificationAsync(submitted.Value.Id, new DecideVerificationRequest(true, null), adminId);
        Assert.True(approved.IsSuccess);
        Assert.Equal("approved", approved.Value.Status);
        Assert.True((await manager.GetMyProfileAsync(userId)).Value.IsVerified);
        await publisher.Received(1).Publish(
            Arg.Is<UserVerificationApproved>(e => e.UserId == userId),
            Arg.Any<CancellationToken>());

        // Admin ban
        accountMgr.SetStatusAsync(userId, AccountStatus.Banned, "fraud", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        var banned = await manager.UpdateUserStatusAsync(userId, new UpdateUserStatusRequest("banned", "fraud"), adminId);
        Assert.True(banned.IsSuccess);
        Assert.Equal("banned", banned.Value.Status);

        await accountMgr.Received(1).SetStatusAsync(userId, AccountStatus.Banned, "fraud", Arg.Any<CancellationToken>());
        await publisher.Received(1).Publish(
            Arg.Is<UserStatusChanged>(e => e.UserId == userId && e.NewStatus == AccountStatus.Banned),
            Arg.Any<CancellationToken>());
        Assert.Equal(2, db.AuditLogEntries.Count());
    }

    [Fact]
    public async Task HostActivatedHandler_adds_host_role_and_creates_HostProfile()
    {
        var (_, db, _, _, meCache, hostCache) = CreateManager();
        var repo = new UsersRepository(db);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var userId = Guid.NewGuid();
        await new UserRegisteredHandler(repo, clock).Handle(
            new UserRegistered(userId, "host@example.com", "Alex Host", "guest", BaseNow),
            CancellationToken.None);

        await new HostActivatedHandler(repo, meCache, hostCache, clock).Handle(
            new HostActivated(userId, "host@example.com", "Alex Host", BaseNow),
            CancellationToken.None);

        var profile = await repo.FindProfileAsync(userId, includeRoles: true, CancellationToken.None);
        Assert.NotNull(profile);
        Assert.True(profile!.HasRole(UserRoles.Guest));
        Assert.True(profile.HasRole(UserRoles.Host));
        Assert.NotNull(await repo.FindHostProfileAsync(userId, CancellationToken.None));
    }

    private static (
        UsersManager Manager,
        UsersDbContext Db,
        IUserAccountManager AccountManager,
        IPublisher Publisher,
        UserMeCache MeCache,
        HostProfileCache HostCache)
        CreateManager()
    {
        var dbOptions = new DbContextOptionsBuilder<UsersDbContext>()
            .UseInMemoryDatabase($"UsersUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new UsersDbContext(dbOptions);
        var repo = new UsersRepository(db);

        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var meCache = new UserMeCache(memoryCache);
        var hostCache = new HostProfileCache(memoryCache);
        var accountMgr = Substitute.For<IUserAccountManager>();
        var publisher = Substitute.For<IPublisher>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var manager = new UsersManager(
            repo,
            meCache,
            hostCache,
            accountMgr,
            new NullHostListingsProvider(),
            new NullHostResponseStatsProvider(),
            publisher,
            clock,
            NullLogger<UsersManager>.Instance);

        return (manager, db, accountMgr, publisher, meCache, hostCache);
    }
}
