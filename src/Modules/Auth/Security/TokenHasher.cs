using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace StayFlow.Modules.Auth.Security;

public sealed class TokenHasher
{
    private readonly byte[] _key;

    public TokenHasher(IConfiguration configuration, IOptions<AuthJwtOptions> jwtOptions)
    {
        var keyMaterial = configuration["Security:TokenHashKey"];

        if (string.IsNullOrWhiteSpace(keyMaterial))
        {
            keyMaterial = jwtOptions.Value.Secret;
        }

        _key = SHA256.HashData(Encoding.UTF8.GetBytes(keyMaterial));
    }

    public string Hash(string value) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value)));
}
