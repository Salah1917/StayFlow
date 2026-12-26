using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StayFlow.Modules.Auth;
using StayFlow.Modules.Auth.Contracts;
using StayFlow.Modules.Auth.Data;
using StayFlow.Modules.Auth.Domain;
using StayFlow.Modules.Auth.Events;
using StayFlow.Modules.Auth.Security;
using StayFlow.Modules.Auth.Services;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.UnitTests.Auth;

public sealed class AuthManagerTests
{
    private static readonly DateTimeOffset BaseNow = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RegisterAsync_creates_guest_account_and_rejects_client_supplied_host_or_admin_roles()
    {
        var (manager, db, publisher, _, _) = CreateManager();

        var hostAttempt = await manager.RegisterAsync(
            new RegisterRequest("host@example.com", "Host User", "ValidPass!1", "host"),
            "127.0.0.1");
        Assert.False(hostAttempt.IsSuccess);
        Assert.Equal(ErrorType.Validation, hostAttempt.Error!.Type);
        Assert.Equal("privileged_role_not_allowed", hostAttempt.Error.Code);

        var adminAttempt = await manager.RegisterAsync(
            new RegisterRequest("admin@example.com", "Admin User", "ValidPass!1", "admin"),
            "127.0.0.1");
        Assert.False(adminAttempt.IsSuccess);
        Assert.Equal(ErrorType.Validation, adminAttempt.Error!.Type);

        var guestResult = await manager.RegisterAsync(
            new RegisterRequest("guest@example.com", "Guest User", "ValidPass!1", null),
            "127.0.0.1");

        Assert.True(guestResult.IsSuccess);
        Assert.Equal(["guest"], guestResult.Value.Roles);
        Assert.True(guestResult.Value.RequiresOtp);
        Assert.Single(db.AuthUsers);
        await publisher.Received(1).Publish(
            Arg.Is<UserRegistered>(e => e.Email == "guest@example.com" && e.RequestedRole == "guest"),
            Arg.Any<CancellationToken>());
        await publisher.Received(1).Publish(
            Arg.Any<OtpRequested>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_verify_otp_login_and_refresh_rotation_work_end_to_end()
    {
        string? capturedOtp = null;
        var publisher = Substitute.For<IPublisher>();
        publisher.When(p => p.Publish(Arg.Any<OtpRequested>(), Arg.Any<CancellationToken>()))
            .Do(call => capturedOtp = call.Arg<OtpRequested>().OtpCode);

        var (manager, _, _, _, _) = CreateManager(publisher: publisher);

        var reg = await manager.RegisterAsync(
            new RegisterRequest("alice@example.com", "Alice Smith", "StrongPass!1", "guest"),
            "10.0.0.1");
        Assert.True(reg.IsSuccess);
        Assert.NotNull(capturedOtp);

        // Login before OTP verification fails
        var unverifiedLogin = await manager.LoginAsync(
            new LoginRequest("alice@example.com", "StrongPass!1"),
            "10.0.0.1",
            "xunit");
        Assert.False(unverifiedLogin.IsSuccess);
        Assert.Equal(ErrorType.Forbidden, unverifiedLogin.Error!.Type);

        // Verify OTP
        var verify = await manager.VerifyOtpAsync(new VerifyOtpRequest("alice@example.com", capturedOtp!));
        Assert.True(verify.IsSuccess);

        // Login succeeds
        var login = await manager.LoginAsync(
            new LoginRequest("alice@example.com", "StrongPass!1"),
            "10.0.0.1",
            "xunit");
        Assert.True(login.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(login.Value.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(login.Value.RefreshToken));

        // Refresh rotates token
        var refreshed = await manager.RefreshAsync(login.Value.RefreshToken, "10.0.0.1");
        Assert.True(refreshed.IsSuccess);
        Assert.NotEqual(login.Value.RefreshToken, refreshed.Value.RefreshToken);

        // Reusing old refresh token triggers family revocation
        var reused = await manager.RefreshAsync(login.Value.RefreshToken, "10.0.0.1");
        Assert.False(reused.IsSuccess);
        Assert.Equal("refresh_token_reused", reused.Error!.Code);

        var followUp = await manager.RefreshAsync(refreshed.Value.RefreshToken, "10.0.0.1");
        Assert.False(followUp.IsSuccess);
    }

    [Fact]
    public async Task BecomeHostAsync_rejects_incomplete_profile_with_missing_fields_and_succeeds_when_complete()
    {
        var snapshots = Substitute.For<IUserProfileSnapshotProvider>();
        var publisher = Substitute.For<IPublisher>();
        string? capturedOtp = null;
        publisher.When(p => p.Publish(Arg.Any<OtpRequested>(), Arg.Any<CancellationToken>()))
            .Do(call => capturedOtp = call.Arg<OtpRequested>().OtpCode);

        var (manager, db, _, _, _) = CreateManager(publisher: publisher, profileSnapshots: snapshots);

        var reg = await manager.RegisterAsync(
            new RegisterRequest("bob@example.com", "Bob Builder", "StrongPass!1", null),
            "10.0.0.1");
        var userId = reg.Value.UserId;
        await manager.VerifyOtpAsync(new VerifyOtpRequest("bob@example.com", capturedOtp!));
        var login = await manager.LoginAsync(new LoginRequest("bob@example.com", "StrongPass!1"), "10.0.0.1", "xunit");
        var originalRefresh = login.Value.RefreshToken;

        // Incomplete profile (missing phone and avatar_url)
        snapshots.GetProfileSnapshotAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserProfileSnapshot(userId, "Bob Builder", null, null));

        var incomplete = await manager.BecomeHostAsync(userId, "10.0.0.1");
        Assert.False(incomplete.IsSuccess);
        Assert.Equal(ErrorType.Validation, incomplete.Error!.Type);
        Assert.Equal("profile_incomplete", incomplete.Error.Code);
        var missing = Assert.IsAssignableFrom<IReadOnlyList<string>>(incomplete.Error.Metadata!["missing_fields"]);
        Assert.Contains("phone", missing);
        Assert.Contains("avatar_url", missing);

        // Complete profile
        snapshots.GetProfileSnapshotAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserProfileSnapshot(userId, "Bob Builder", "+201001234567", "https://cdn.local/avatar.jpg"));

        var becomeHost = await manager.BecomeHostAsync(userId, "10.0.0.1");
        Assert.True(becomeHost.IsSuccess);
        Assert.Contains(UserRoles.Guest, becomeHost.Value.User.Roles);
        Assert.Contains(UserRoles.Host, becomeHost.Value.User.Roles);

        // Old refresh token should be revoked
        var oldRefreshAttempt = await manager.RefreshAsync(originalRefresh, "10.0.0.1");
        Assert.False(oldRefreshAttempt.IsSuccess);

        await publisher.Received(1).Publish(
            Arg.Is<HostActivated>(e => e.UserId == userId && e.Email == "bob@example.com"),
            Arg.Any<CancellationToken>());

        // Calling BecomeHost again is idempotent (200) and does not re-publish HostActivated
        var idempotent = await manager.BecomeHostAsync(userId, "10.0.0.1");
        Assert.True(idempotent.IsSuccess);
        Assert.Contains(UserRoles.Host, idempotent.Value.User.Roles);
        await publisher.Received(1).Publish(Arg.Any<HostActivated>(), Arg.Any<CancellationToken>());
    }

    private static (AuthManager Manager, AuthDbContext Db, IPublisher Publisher, IUserProfileSnapshotProvider Snapshots, IClock Clock)
        CreateManager(
            IPublisher? publisher = null,
            IUserProfileSnapshotProvider? profileSnapshots = null)
    {
        var dbOptions = new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase($"AuthUnitTests_{Guid.NewGuid():N}")
            .Options;
        var db = new AuthDbContext(dbOptions);

        var jwtOptions = Options.Create(new AuthJwtOptions
        {
            Secret = "unit-test-super-secret-signing-key-at-least-32-bytes",
            Issuer = "StayFlow",
            Audience = "StayFlow",
            AccessTokenExpiryMinutes = 15,
            RefreshTokenExpiryDays = 7
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:TokenHashKey"] = "unit-test-hash-key" })
            .Build();

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(BaseNow);

        var pub = publisher ?? Substitute.For<IPublisher>();
        var snaps = profileSnapshots ?? Substitute.For<IUserProfileSnapshotProvider>();

        var manager = new AuthManager(
            db,
            pub,
            new TokenHasher(config, jwtOptions),
            new AccessTokenService(jwtOptions),
            snaps,
            clock,
            jwtOptions,
            NullLogger<AuthManager>.Instance);

        return (manager, db, pub, snaps, clock);
    }
}
