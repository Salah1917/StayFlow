namespace StayFlow.Modules.Auth.Contracts;

public sealed record AuthUserSummary(
    Guid UserId,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    string Status);

public sealed record RegisterResponse(
    Guid UserId,
    string Email,
    string Status,
    IReadOnlyList<string> Roles,
    bool RequiresOtp);

public sealed record AccessTokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    AuthUserSummary? User);

public sealed record RefreshResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    AuthUserSummary User);

public sealed record MessageResponse(string Message);

public sealed record AuthSession(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    AuthUserSummary User);
