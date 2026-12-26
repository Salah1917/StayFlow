using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Users.Domain;

/// <summary>
/// Host-specific profile details and tokenized payout method reference.
/// Keyed by <see cref="UserId"/> (one host profile per host).
/// </summary>
public sealed class HostProfile : Entity<Guid>
{
    public const int MaxAboutLength = 1000;
    public const int MaxResponseTimeHintLength = 50;
    public const int MaxWorkLength = 100;
    public const int MaxLocationLength = 120;
    public const int MaxPayoutTokenLength = 256;
    public const int MaxPayoutLabelLength = 100;

    private HostProfile()
    {
    }

    private HostProfile(Guid userId, DateTimeOffset now)
        : base(userId)
    {
        Languages = [];
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid UserId => Id;

    public string? About { get; private set; }

    public List<string> Languages { get; private set; } = [];

    public string? ResponseTimeHint { get; private set; }

    public string? Work { get; private set; }

    public string? Location { get; private set; }

    public string? PayoutMethodToken { get; private set; }

    public string? PayoutMethodLabel { get; private set; }

    public DateTimeOffset? PayoutMethodUpdatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasPayoutMethod => !string.IsNullOrWhiteSpace(PayoutMethodToken);

    public static HostProfile Create(Guid userId, DateTimeOffset now) => new(userId, now);

    public void Update(
        string? about,
        IReadOnlyList<string>? languages,
        string? responseTimeHint,
        string? work,
        string? location,
        DateTimeOffset now)
    {
        if (about is not null)
        {
            var trimmed = about.Trim();
            if (trimmed.Length > MaxAboutLength)
            {
                throw new DomainException($"About cannot exceed {MaxAboutLength} characters.");
            }
            About = trimmed.Length == 0 ? null : trimmed;
        }

        if (languages is not null)
        {
            Languages = languages
                .Select(l => l.Trim().ToLowerInvariant())
                .Where(l => l.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToList();
        }

        if (responseTimeHint is not null)
        {
            var trimmed = responseTimeHint.Trim().ToLowerInvariant();
            if (trimmed.Length > MaxResponseTimeHintLength)
            {
                throw new DomainException($"Response time hint cannot exceed {MaxResponseTimeHintLength} characters.");
            }
            ResponseTimeHint = trimmed.Length == 0 ? null : trimmed;
        }

        if (work is not null)
        {
            var trimmed = work.Trim();
            if (trimmed.Length > MaxWorkLength)
            {
                throw new DomainException($"Work cannot exceed {MaxWorkLength} characters.");
            }
            Work = trimmed.Length == 0 ? null : trimmed;
        }

        if (location is not null)
        {
            var trimmed = location.Trim();
            if (trimmed.Length > MaxLocationLength)
            {
                throw new DomainException($"Location cannot exceed {MaxLocationLength} characters.");
            }
            Location = trimmed.Length == 0 ? null : trimmed;
        }

        UpdatedAt = now;
    }

    public void SetPayoutMethod(string token, string maskedLabel, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainException("Payout method token is required.");
        }

        var trimmedToken = token.Trim();
        if (trimmedToken.Length > MaxPayoutTokenLength)
        {
            throw new DomainException($"Payout token cannot exceed {MaxPayoutTokenLength} characters.");
        }

        // Guard against accidentally storing raw bank account / card / IBAN numbers.
        if (trimmedToken.All(char.IsDigit) && trimmedToken.Length >= 8)
        {
            throw new DomainException("Raw bank account or card numbers must not be stored; provide a tokenized reference.");
        }

        var trimmedLabel = string.IsNullOrWhiteSpace(maskedLabel) ? "Payout method" : maskedLabel.Trim();
        if (trimmedLabel.Length > MaxPayoutLabelLength)
        {
            throw new DomainException($"Payout label cannot exceed {MaxPayoutLabelLength} characters.");
        }

        PayoutMethodToken = trimmedToken;
        PayoutMethodLabel = trimmedLabel;
        PayoutMethodUpdatedAt = now;
        UpdatedAt = now;
    }
}
