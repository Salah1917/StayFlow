using StayFlow.SharedKernel.Accounts;
using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Users.Domain;

public sealed class UserProfile : Entity<Guid>
{
    public const int MaxEmailLength = 320;
    public const int MaxFullNameLength = 200;
    public const int MaxBioLength = 1000;
    public const int MaxPhoneLength = 32;
    public const int MaxProfileUrlLength = 2048;

    private UserProfile()
    {
    }

    private UserProfile(Guid id, string email, string fullName, DateTimeOffset now)
        : base(id)
    {
        Email = email;
        FullName = fullName;
        Status = AccountStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Email { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public string? AvatarUrl { get; private set; }

    public string? Bio { get; private set; }

    public bool IsVerified { get; private set; }

    public AccountStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public List<UserProfileRole> Roles { get; } = [];

    public string FirstName
    {
        get
        {
            var trimmed = FullName.Trim();
            var spaceIndex = trimmed.IndexOf(' ');
            return spaceIndex <= 0 ? trimmed : trimmed[..spaceIndex];
        }
    }

    public static UserProfile Register(
        Guid userId,
        string email,
        string fullName,
        IEnumerable<string> roles,
        DateTimeOffset now)
    {
        Guard.ThrowIfNullOrWhiteSpace(email, nameof(email));
        Guard.ThrowIfNullOrWhiteSpace(fullName, nameof(fullName));

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var trimmedName = fullName.Trim();

        if (normalizedEmail.Length > MaxEmailLength)
        {
            throw new DomainException($"Email cannot exceed {MaxEmailLength} characters.");
        }

        if (!normalizedEmail.Contains('@') || normalizedEmail.Any(char.IsWhiteSpace))
        {
            throw new DomainException("Email is not valid.");
        }

        if (trimmedName.Length > MaxFullNameLength)
        {
            throw new DomainException($"Full name cannot exceed {MaxFullNameLength} characters.");
        }

        var profile = new UserProfile(userId, normalizedEmail, trimmedName, now);

        foreach (var role in roles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            profile.AddRole(role);
        }

        return profile;
    }

    public IReadOnlyCollection<string> GetRoleNames() =>
        Roles.Select(role => role.Role).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public bool HasRole(string role) =>
        Roles.Any(existing => string.Equals(existing.Role, role, StringComparison.OrdinalIgnoreCase));

    public void AddRole(string role)
    {
        Guard.ThrowIfNullOrWhiteSpace(role, nameof(role));

        var normalized = role.Trim().ToLowerInvariant();
        if (!UserRoles.IsValid(normalized))
        {
            throw new DomainException($"Invalid role '{normalized}'.");
        }

        if (HasRole(normalized))
        {
            return;
        }

        Roles.Add(UserProfileRole.Create(Id, normalized));
    }

    public void UpdateProfile(
        string? fullName,
        string? phone,
        string? avatarUrl,
        string? bio,
        DateTimeOffset now)
    {
        if (fullName is not null)
        {
            var trimmed = fullName.Trim();
            if (trimmed.Length == 0)
            {
                throw new DomainException("Full name cannot be empty.");
            }

            if (trimmed.Length > MaxFullNameLength)
            {
                throw new DomainException($"Full name cannot exceed {MaxFullNameLength} characters.");
            }

            FullName = trimmed;
        }

        if (phone is not null)
        {
            Phone = NormalizeOptionalText(phone, MaxPhoneLength, "Phone");
        }

        if (avatarUrl is not null)
        {
            AvatarUrl = NormalizeOptionalUrl(avatarUrl, "Avatar URL");
        }

        if (bio is not null)
        {
            Bio = NormalizeOptionalText(bio, MaxBioLength, "Bio");
        }

        UpdatedAt = now;
    }

    public void MarkVerified(DateTimeOffset now)
    {
        IsVerified = true;
        UpdatedAt = now;
    }

    public void ChangeStatus(AccountStatus status, DateTimeOffset now)
    {
        Status = status;
        UpdatedAt = now;
    }

    private static string? NormalizeOptionalText(string value, int maxLength, string fieldName)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"{fieldName} cannot exceed {maxLength} characters.");
        }

        return trimmed;
    }

    private static string? NormalizeOptionalUrl(string value, string fieldName)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > MaxProfileUrlLength)
        {
            throw new DomainException($"{fieldName} cannot exceed {MaxProfileUrlLength} characters.");
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException($"{fieldName} must be an absolute http or https URL.");
        }

        return trimmed;
    }
}
