namespace StayFlow.Modules.Auth.Entities;

public sealed class OtpCode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string CodeHash { get; set; } = string.Empty;

    public string Purpose { get; set; } = OtpPurposes.EmailVerification;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; set; }

    public int AttemptCount { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}

public static class OtpPurposes
{
    public const string EmailVerification = "email_verification";
}
