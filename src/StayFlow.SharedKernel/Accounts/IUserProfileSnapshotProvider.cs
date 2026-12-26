namespace StayFlow.SharedKernel.Accounts;

/// <summary>
/// Minimal user profile snapshot exposed across module boundaries (e.g., Auth
/// checking profile completeness during the <c>become-host</c> flow).
/// </summary>
public sealed record UserProfileSnapshot(
    Guid UserId,
    string FullName,
    string? Phone,
    string? AvatarUrl);

public interface IUserProfileSnapshotProvider
{
    Task<UserProfileSnapshot?> GetProfileSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
