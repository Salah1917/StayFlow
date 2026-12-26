using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StayFlow.Modules.Auth.Domain;

namespace StayFlow.Modules.Auth.Security;

public sealed class AccessTokenService
{
    private readonly AuthJwtOptions _options;
    private readonly JsonWebTokenHandler _handler = new();

    public AccessTokenService(IOptions<AuthJwtOptions> options)
    {
        _options = options.Value;
    }

    public (string Token, DateTimeOffset ExpiresAt) Create(AuthUser user)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.AccessTokenExpiryMinutes);

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("user_id", user.Id.ToString()),
            new("email", user.Email),
            new("full_name", user.FullName),
            new("jti", Guid.NewGuid().ToString())
        };

        claims.AddRange(user.GetRoleNames().Select(role => new Claim("role", role)));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret)),
                SecurityAlgorithms.HmacSha256)
        };

        return (_handler.CreateToken(descriptor), expiresAt);
    }
}
