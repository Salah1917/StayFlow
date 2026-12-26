using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StayFlow.Modules.Auth.Contracts;
using StayFlow.Modules.Auth.Data;
using StayFlow.Modules.Auth.Domain;
using StayFlow.Modules.Auth.Entities;
using StayFlow.Modules.Auth.Events;
using StayFlow.Modules.Auth.Security;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Events;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Auth.Services;

public sealed class AuthManager : IAuthApi
{
    public const int BcryptWorkFactor = 12;
    public const int MaxFailedLoginAttempts = 5;
    public const int MaxOtpAttempts = 5;
    public const int MaxOtpSendsPerHour = 3;

    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OtpResendWindow = TimeSpan.FromHours(1);

    private readonly AuthDbContext _db;
    private readonly IPublisher _publisher;
    private readonly TokenHasher _hasher;
    private readonly AccessTokenService _accessTokens;
    private readonly IUserProfileSnapshotProvider _profileSnapshots;
    private readonly IClock _clock;
    private readonly AuthJwtOptions _jwtOptions;
    private readonly ILogger<AuthManager> _logger;

    public AuthManager(
        AuthDbContext db,
        IPublisher publisher,
        TokenHasher hasher,
        AccessTokenService accessTokens,
        IUserProfileSnapshotProvider profileSnapshots,
        IClock clock,
        IOptions<AuthJwtOptions> jwtOptions,
        ILogger<AuthManager> logger)
    {
        _db = db;
        _publisher = publisher;
        _hasher = hasher;
        _accessTokens = accessTokens;
        _profileSnapshots = profileSnapshots;
        _clock = clock;
        _jwtOptions = jwtOptions.Value;
        _logger = logger;
    }

    public async Task<Result<RegisterResponse>> RegisterAsync(
        RegisterRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var requested = request.Role.Trim().ToLowerInvariant();
            if (requested != UserRoles.Guest)
            {
                return Fail<RegisterResponse>(
                    "privileged_role_not_allowed",
                    "Self-registration only creates guest accounts.",
                    ErrorType.Validation);
            }
        }

        if (!PasswordHasher.IsCompliant(request.Password))
        {
            return Fail<RegisterResponse>("password_policy", PasswordPolicyAttribute.PolicyMessage, ErrorType.Validation);
        }

        var email = NormalizeEmail(request.Email);
        if (await _db.AuthUsers.AnyAsync(user => user.Email == email, cancellationToken))
        {
            return Fail<RegisterResponse>("email_in_use", "Email already registered", ErrorType.Conflict);
        }

        var now = _clock.UtcNow;
        var user = AuthUser.Register(
            email,
            request.FullName,
            PasswordHasher.Hash(request.Password),
            now,
            [UserRoles.Guest]);

        _db.AuthUsers.Add(user);

        var otp = IssueOtp(user.Id, now);
        _db.OtpCodes.Add(otp.Entity);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await _db.AuthUsers.AsNoTracking().AnyAsync(existing => existing.Email == email, cancellationToken))
            {
                return Fail<RegisterResponse>("email_in_use", "Email already registered", ErrorType.Conflict);
            }

            throw;
        }

        await _publisher.Publish(
            new UserRegistered(user.Id, user.Email, user.FullName, UserRoles.Guest, now),
            cancellationToken);
        await _publisher.Publish(
            new OtpRequested(user.Id, user.Email, otp.RawCode, otp.ExpiresAt),
            cancellationToken);

        _logger.LogInformation(
            "Registered guest user {UserId} from {IpAddress}",
            user.Id,
            ipAddress ?? "unknown");

        return Result<RegisterResponse>.Success(new RegisterResponse(
            user.Id,
            user.Email,
            user.Status.ToString().ToLowerInvariant(),
            user.GetRoleNames().ToList(),
            RequiresOtp: true));
    }

    public async Task<Result<AuthSession>> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var email = NormalizeEmail(request.Email);
        var user = await _db.AuthUsers
            .Include(existing => existing.Roles)
            .SingleOrDefaultAsync(existing => existing.Email == email, cancellationToken);

        if (user is null)
        {
            PasswordHasher.Verify(request.Password, PasswordHasher.DummyHash);
            RecordAttempt(null, email, ipAddress, userAgent, LoginOutcomes.InvalidCredentials, now);
            return Fail<AuthSession>("invalid_credentials", "Invalid email or password", ErrorType.Unauthorized);
        }

        if (user.IsLockedOut(now))
        {
            RecordAttempt(user.Id, email, ipAddress, userAgent, LoginOutcomes.LockedOut, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Fail<AuthSession>("account_locked",
                "Too many failed login attempts. Try again later.", ErrorType.Failure);
        }

        if (!PasswordHasher.Verify(request.Password, user.PasswordHash))
        {
            var locked = user.RegisterFailedLogin(now, MaxFailedLoginAttempts, LockoutDuration);
            RecordAttempt(
                user.Id,
                email,
                ipAddress,
                userAgent,
                locked ? LoginOutcomes.LockedOut : LoginOutcomes.InvalidCredentials,
                now);
            await _db.SaveChangesAsync(cancellationToken);

            if (locked)
            {
                _logger.LogWarning("Locked account {UserId} after repeated failed logins", user.Id);
                return Fail<AuthSession>("account_locked",
                    "Too many failed login attempts. Account locked for 15 minutes.", ErrorType.Failure);
            }

            _logger.LogWarning("Failed login for user {UserId} from {IpAddress}", user.Id, ipAddress ?? "unknown");
            return Fail<AuthSession>("invalid_credentials", "Invalid email or password", ErrorType.Unauthorized);
        }

        if (user.Status == UserStatus.Pending)
        {
            RecordAttempt(user.Id, email, ipAddress, userAgent, LoginOutcomes.Unverified, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Fail<AuthSession>("email_not_verified", "Account not verified", ErrorType.Forbidden);
        }

        if (user.Status is UserStatus.Suspended or UserStatus.Banned)
        {
            var outcome = user.Status == UserStatus.Suspended
                ? LoginOutcomes.Suspended
                : LoginOutcomes.Banned;

            RecordAttempt(user.Id, email, ipAddress, userAgent, outcome, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Fail<AuthSession>(
                user.Status == UserStatus.Suspended ? "account_suspended" : "account_banned",
                $"Account {user.Status.ToString().ToLowerInvariant()}",
                ErrorType.Forbidden);
        }

        user.RecordSuccessfulLogin(now);

        var (accessToken, accessExpiresAt) = _accessTokens.Create(user);
        var refreshToken = IssueRefreshToken(user.Id, Guid.NewGuid(), ipAddress, now);
        _db.RefreshTokens.Add(refreshToken.Entity);
        RecordAttempt(user.Id, email, ipAddress, userAgent, LoginOutcomes.Success, now);

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} logged in from {IpAddress}", user.Id, ipAddress ?? "unknown");

        return Result<AuthSession>.Success(new AuthSession(
            accessToken,
            accessExpiresAt,
            refreshToken.RawToken,
            refreshToken.Entity.ExpiresAt,
            ToSummary(user)));
    }

    public async Task<Result<AuthSession>> RefreshAsync(
        string? refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Fail<AuthSession>("refresh_token_missing", "Refresh token missing", ErrorType.Unauthorized);
        }

        var now = _clock.UtcNow;
        var hash = _hasher.Hash(refreshToken);
        var token = await _db.RefreshTokens
            .Include(existing => existing.User)
            .ThenInclude(user => user.Roles)
            .SingleOrDefaultAsync(existing => existing.TokenHash == hash, cancellationToken);

        if (token is null)
        {
            return Fail<AuthSession>("invalid_refresh_token", "Invalid refresh token", ErrorType.Unauthorized);
        }

        if (token.RevokedAt is not null || token.ReplacedByTokenId is not null)
        {
            await RevokeAllForUserAsync(token.UserId, "reuse_detected", cancellationToken);
            _logger.LogWarning("Refresh token reuse detected for user {UserId}; revoked all active tokens", token.UserId);
            return Fail<AuthSession>("refresh_token_reused", "Refresh token has already been used", ErrorType.Unauthorized);
        }

        if (token.ExpiresAt <= now)
        {
            token.RevokedAt = now;
            token.RevokedReason = "expired";
            await _db.SaveChangesAsync(cancellationToken);
            return Fail<AuthSession>("refresh_token_expired", "Refresh token expired", ErrorType.Unauthorized);
        }

        var user = token.User;

        if (user.Status != UserStatus.Active)
        {
            await RevokeAllForUserAsync(user.Id, "inactive_account", cancellationToken);
            return user.Status == UserStatus.Pending
                ? Fail<AuthSession>("email_not_verified", "Account not verified", ErrorType.Forbidden)
                : Fail<AuthSession>("account_inactive", $"Account {user.Status.ToString().ToLowerInvariant()}", ErrorType.Forbidden);
        }

        var rotated = IssueRefreshToken(user.Id, token.FamilyId, ipAddress, now);
        token.RevokedAt = now;
        token.RevokedReason = "rotated";
        token.ReplacedByTokenId = rotated.Entity.Id;
        _db.RefreshTokens.Add(rotated.Entity);

        var (accessToken, accessExpiresAt) = _accessTokens.Create(user);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Rotated refresh token for user {UserId}", user.Id);

        return Result<AuthSession>.Success(new AuthSession(
            accessToken,
            accessExpiresAt,
            rotated.RawToken,
            rotated.Entity.ExpiresAt,
            ToSummary(user)));
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = _hasher.Hash(refreshToken);
        var token = await _db.RefreshTokens
            .SingleOrDefaultAsync(existing => existing.TokenHash == hash, cancellationToken);

        if (token is null || token.RevokedAt is not null)
        {
            return;
        }

        token.RevokedAt = _clock.UtcNow;
        token.RevokedReason = "logout";
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Logged out user {UserId}; refresh token revoked", token.UserId);
    }

    public async Task<int> LogoutAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var count = await RevokeAllForUserAsync(userId, "logout_all", cancellationToken);
        _logger.LogInformation("Revoked {Count} refresh token(s) for user {UserId}", count, userId);
        return count;
    }

    public async Task<Result<MessageResponse>> VerifyOtpAsync(
        VerifyOtpRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var email = NormalizeEmail(request.Email);
        var user = await _db.AuthUsers
            .Include(existing => existing.Roles)
            .SingleOrDefaultAsync(existing => existing.Email == email, cancellationToken);

        if (user is null)
        {
            return Fail<MessageResponse>("invalid_otp", "Invalid or expired OTP", ErrorType.Validation);
        }

        if (user.Status == UserStatus.Active)
        {
            return Result<MessageResponse>.Success(new MessageResponse("Account already verified"));
        }

        var otp = await _db.OtpCodes
            .Where(code => code.UserId == user.Id &&
                code.Purpose == OtpPurposes.EmailVerification &&
                code.ConsumedAt == null)
            .OrderByDescending(code => code.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (otp is null)
        {
            return Fail<MessageResponse>("invalid_otp", "Invalid or expired OTP", ErrorType.Validation);
        }

        if (otp.ExpiresAt <= now)
        {
            return Fail<MessageResponse>("otp_expired", "OTP expired", ErrorType.Validation);
        }

        if (otp.AttemptCount >= MaxOtpAttempts)
        {
            return Fail<MessageResponse>("too_many_otp_attempts",
                "Too many OTP attempts. Request a new code.", ErrorType.Failure);
        }

        if (!FixedTimeEquals(otp.CodeHash, _hasher.Hash(request.OtpCode)))
        {
            otp.AttemptCount++;
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("Failed OTP verification for user {UserId} ({Attempts} attempts)",
                user.Id, otp.AttemptCount);
            return Fail<MessageResponse>("invalid_otp", "Invalid OTP", ErrorType.Validation);
        }

        otp.ConsumedAt = now;
        user.VerifyEmail(now);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Verified email for user {UserId}", user.Id);
        return Result<MessageResponse>.Success(new MessageResponse("Account verified"));
    }

    public async Task<Result<MessageResponse>> ResendOtpAsync(
        ResendOtpRequest request,
        CancellationToken cancellationToken = default)
    {
        var genericMessage = "If the account requires verification, a new code has been sent.";
        var now = _clock.UtcNow;
        var email = NormalizeEmail(request.Email);
        var user = await _db.AuthUsers.SingleOrDefaultAsync(existing => existing.Email == email, cancellationToken);

        if (user is null || user.Status != UserStatus.Pending)
        {
            return Result<MessageResponse>.Success(new MessageResponse(genericMessage));
        }

        var windowStart = now.Subtract(OtpResendWindow);
        var recentSends = await _db.OtpCodes
            .CountAsync(code => code.UserId == user.Id &&
                code.Purpose == OtpPurposes.EmailVerification &&
                code.CreatedAt >= windowStart, cancellationToken);

        if (recentSends >= MaxOtpSendsPerHour)
        {
            return Fail<MessageResponse>("too_many_otp_requests",
                "Too many OTP requests. Try again later.", ErrorType.Failure);
        }

        var activeCodes = await _db.OtpCodes
            .Where(code => code.UserId == user.Id && code.ConsumedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var code in activeCodes)
        {
            code.ConsumedAt = now;
        }

        var otp = IssueOtp(user.Id, now);
        _db.OtpCodes.Add(otp.Entity);
        await _publisher.Publish(new OtpRequested(user.Id, user.Email, otp.RawCode, otp.ExpiresAt), cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Re-issued OTP for user {UserId}", user.Id);
        return Result<MessageResponse>.Success(new MessageResponse(genericMessage));
    }

    public async Task<Result<MessageResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var genericMessage = "If an account exists for that email, a password reset link has been sent.";
        var now = _clock.UtcNow;
        var email = NormalizeEmail(request.Email);
        var user = await _db.AuthUsers.SingleOrDefaultAsync(existing => existing.Email == email, cancellationToken);

        if (user is null)
        {
            return Result<MessageResponse>.Success(new MessageResponse(genericMessage));
        }

        var outstanding = await _db.PasswordResetTokens
            .Where(token => token.UserId == user.Id && token.UsedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in outstanding)
        {
            token.UsedAt = now;
        }

        var rawToken = TokenGenerator.CreatePasswordResetToken();
        var resetToken = new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = _hasher.Hash(rawToken),
            CreatedAt = now,
            ExpiresAt = now.Add(PasswordResetLifetime),
            RequestedByIp = ipAddress
        };

        _db.PasswordResetTokens.Add(resetToken);
        await _db.SaveChangesAsync(cancellationToken);
        await _publisher.Publish(
            new PasswordResetRequested(user.Id, user.Email, rawToken, resetToken.ExpiresAt),
            cancellationToken);

        _logger.LogInformation("Issued password reset for user {UserId}", user.Id);
        return Result<MessageResponse>.Success(new MessageResponse(genericMessage));
    }

    public async Task<Result<MessageResponse>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var hash = _hasher.Hash(request.Token);
        var token = await _db.PasswordResetTokens
            .SingleOrDefaultAsync(existing => existing.TokenHash == hash, cancellationToken);

        if (token is null || token.UsedAt is not null || token.ExpiresAt <= now)
        {
            return Fail<MessageResponse>("invalid_or_expired_token", "Token invalid or expired", ErrorType.Validation);
        }

        if (!PasswordHasher.IsCompliant(request.NewPassword))
        {
            return Fail<MessageResponse>("password_policy", PasswordPolicyAttribute.PolicyMessage, ErrorType.Validation);
        }

        var user = await _db.AuthUsers.SingleOrDefaultAsync(existing => existing.Id == token.UserId, cancellationToken);
        if (user is null)
        {
            return Fail<MessageResponse>("invalid_or_expired_token", "Token invalid or expired", ErrorType.Validation);
        }

        user.ChangePassword(PasswordHasher.Hash(request.NewPassword), now);
        token.UsedAt = now;
        await RevokeActiveRefreshTokensAsync(user.Id, "password_reset", now, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Password reset completed for user {UserId}", user.Id);
        return Result<MessageResponse>.Success(new MessageResponse("Password updated"));
    }

    public async Task<Result<AuthSession>> BecomeHostAsync(
        Guid userId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var user = await _db.AuthUsers
            .Include(existing => existing.Roles)
            .SingleOrDefaultAsync(existing => existing.Id == userId, cancellationToken);

        if (user is null)
        {
            return Fail<AuthSession>("user_not_found", "User not found.", ErrorType.NotFound);
        }

        if (user.Status == UserStatus.Pending)
        {
            return Fail<AuthSession>(
                "email_not_verified",
                "Verify your email before becoming a host.",
                ErrorType.Forbidden);
        }

        if (user.Status is UserStatus.Suspended or UserStatus.Banned)
        {
            return Fail<AuthSession>(
                "account_inactive",
                $"Account {user.Status.ToString().ToLowerInvariant()}.",
                ErrorType.Forbidden);
        }

        if (user.HasRole(UserRoles.Host))
        {
            var (existingAccessToken, existingAccessExpires) = _accessTokens.Create(user);
            var existingRefresh = IssueRefreshToken(user.Id, Guid.NewGuid(), ipAddress, now);
            _db.RefreshTokens.Add(existingRefresh.Entity);
            await _db.SaveChangesAsync(cancellationToken);

            return Result<AuthSession>.Success(new AuthSession(
                existingAccessToken,
                existingAccessExpires,
                existingRefresh.RawToken,
                existingRefresh.Entity.ExpiresAt,
                ToSummary(user)));
        }

        var snapshot = await _profileSnapshots.GetProfileSnapshotAsync(userId, cancellationToken);
        var missingFields = GetMissingHostProfileFields(snapshot);
        if (missingFields.Count > 0)
        {
            return Result<AuthSession>.Failure(new Error(
                "profile_incomplete",
                $"Complete your profile before becoming a host. Missing fields: {string.Join(", ", missingFields)}.",
                ErrorType.Validation,
                new Dictionary<string, object?> { ["missing_fields"] = missingFields }));
        }

        user.AddRole(UserRoles.Host);
        await RevokeActiveRefreshTokensAsync(user.Id, "host_activated", now, cancellationToken);

        var (accessToken, accessExpiresAt) = _accessTokens.Create(user);
        var refreshToken = IssueRefreshToken(user.Id, Guid.NewGuid(), ipAddress, now);
        _db.RefreshTokens.Add(refreshToken.Entity);

        await _db.SaveChangesAsync(cancellationToken);

        await _publisher.Publish(
            new HostActivated(user.Id, user.Email, user.FullName, now),
            cancellationToken);

        _logger.LogInformation("Activated host role for user {UserId}", user.Id);

        return Result<AuthSession>.Success(new AuthSession(
            accessToken,
            accessExpiresAt,
            refreshToken.RawToken,
            refreshToken.Entity.ExpiresAt,
            ToSummary(user)));
    }

    public async Task<Result<AuthUserSummary>> GetUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.AuthUsers
            .Include(existing => existing.Roles)
            .SingleOrDefaultAsync(existing => existing.Id == userId, cancellationToken);

        return user is null
            ? Fail<AuthUserSummary>("user_not_found", "User not found.", ErrorType.NotFound)
            : Result<AuthUserSummary>.Success(ToSummary(user));
    }

    public async Task<Result> SetUserStatusAsync(
        Guid userId,
        UserStatus status,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.AuthUsers
            .Include(existing => existing.Roles)
            .SingleOrDefaultAsync(existing => existing.Id == userId, cancellationToken);

        if (user is null)
        {
            return Result.Failure(new Error("user_not_found", "User not found.", ErrorType.NotFound));
        }

        if (user.Status == status)
        {
            return Result.Success();
        }

        user.SetStatus(status, _clock.UtcNow);

        if (status is UserStatus.Suspended or UserStatus.Banned)
        {
            await LogoutAllAsync(userId, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(reason))
        {
            _logger.LogInformation("Changed status of user {UserId} to {Status}: {Reason}", userId, status, reason);
        }

        return Result.Success();
    }

    private static IReadOnlyList<string> GetMissingHostProfileFields(UserProfileSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return ["full_name", "phone", "avatar_url"];
        }

        var missing = new List<string>(3);
        if (string.IsNullOrWhiteSpace(snapshot.FullName))
        {
            missing.Add("full_name");
        }
        if (string.IsNullOrWhiteSpace(snapshot.Phone))
        {
            missing.Add("phone");
        }
        if (string.IsNullOrWhiteSpace(snapshot.AvatarUrl))
        {
            missing.Add("avatar_url");
        }

        return missing;
    }

    private AuthUserSummary ToSummary(AuthUser user) =>
        new(user.Id, user.Email, user.FullName, user.GetRoleNames().ToList(), user.Status.ToString().ToLowerInvariant());

    private (OtpCode Entity, string RawCode, DateTimeOffset ExpiresAt) IssueOtp(Guid userId, DateTimeOffset now)
    {
        var rawCode = TokenGenerator.CreateOtp();
        var expiresAt = now.Add(OtpLifetime);
        var entity = new OtpCode
        {
            UserId = userId,
            CodeHash = _hasher.Hash(rawCode),
            Purpose = OtpPurposes.EmailVerification,
            CreatedAt = now,
            ExpiresAt = expiresAt
        };

        return (entity, rawCode, expiresAt);
    }

    private (RefreshToken Entity, string RawToken) IssueRefreshToken(
        Guid userId,
        Guid familyId,
        string? ipAddress,
        DateTimeOffset now)
    {
        var rawToken = TokenGenerator.CreateRefreshToken();
        var entity = new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = _hasher.Hash(rawToken),
            CreatedAt = now,
            ExpiresAt = now.AddDays(_jwtOptions.RefreshTokenExpiryDays),
            CreatedByIp = ipAddress
        };

        return (entity, rawToken);
    }

    private async Task<int> RevokeActiveRefreshTokensAsync(
        Guid userId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tokens = await _db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.RevokedAt = now;
            token.RevokedReason = reason;
        }

        return tokens.Count;
    }

    private async Task<int> RevokeAllForUserAsync(
        Guid userId,
        string reason,
        CancellationToken cancellationToken)
    {
        var count = await RevokeActiveRefreshTokensAsync(userId, reason, _clock.UtcNow, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return count;
    }

    private void RecordAttempt(
        Guid? userId,
        string email,
        string? ipAddress,
        string? userAgent,
        string outcome,
        DateTimeOffset now)
    {
        _db.LoginAttempts.Add(new LoginAttempt
        {
            UserId = userId,
            Email = email,
            IpAddress = ipAddress ?? "unknown",
            UserAgent = userAgent,
            Outcome = outcome,
            AttemptedAt = now
        });
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);

        return leftBytes.Length == rightBytes.Length &&
            CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static Result<T> Fail<T>(
        string code,
        string description,
        ErrorType type = ErrorType.Failure) =>
        Result<T>.Failure(new Error(code, description, type));
}
