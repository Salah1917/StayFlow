using StayFlow.Modules.Auth.Contracts;
using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Auth;

/// <summary>
/// Public facade for the Auth module.
/// </summary>
public interface IAuthApi
{
    Task<Result<RegisterResponse>> RegisterAsync(
        RegisterRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthSession>> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);

    Task<Result<AuthSession>> RefreshAsync(
        string? refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);

    Task<int> LogoutAllAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> VerifyOtpAsync(
        VerifyOtpRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> ResendOtpAsync(
        ResendOtpRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<MessageResponse>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AuthSession>> BecomeHostAsync(
        Guid userId,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthUserSummary>> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
