using Microsoft.Extensions.Logging;
using StayFlow.Modules.Auth.Domain;
using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Auth.Services;

public sealed class AuthAccountManager(AuthManager auth, ILogger<AuthAccountManager> logger) : IUserAccountManager
{
    private readonly ILogger<AuthAccountManager> _logger = logger;

    public Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Revoking all sessions for user {UserId}", userId);
        return auth.LogoutAllAsync(userId, cancellationToken);
    }

    public Task<Result> SetStatusAsync(
        Guid userId,
        AccountStatus status,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Setting status {Status} for user {UserId}", status, userId);
        var userStatus = status switch
        {
            AccountStatus.Active => UserStatus.Active,
            AccountStatus.Suspended => UserStatus.Suspended,
            AccountStatus.Banned => UserStatus.Banned,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown account status.")
        };

        return auth.SetUserStatusAsync(userId, userStatus, reason, cancellationToken);
    }
}
