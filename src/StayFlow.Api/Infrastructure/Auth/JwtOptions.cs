namespace StayFlow.Api.Infrastructure.Auth;

/// <summary>
/// JWT settings bound from the <c>Jwt</c> configuration section.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Secret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "StayFlow";

    public string Audience { get; set; } = "StayFlow";

    public int AccessTokenExpiryMinutes { get; set; } = 15;

    public int RefreshTokenExpiryDays { get; set; } = 7;
}
