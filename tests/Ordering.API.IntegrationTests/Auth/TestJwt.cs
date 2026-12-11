using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Ordering.API.IntegrationTests.Auth;

public static class TestJwt
{
    public const string Issuer = "https://test-issuer";
    public const string Audience = "ecommerce-api";
    // Test-only key, not a real secret (HS256 needs at least 32 bytes)
    public static readonly SymmetricSecurityKey SigningKey =
        new(Encoding.UTF8.GetBytes("test-only-signing-key-32-bytes-minimum!"));

    public static string CreateToken(string userId, params string[] roles)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = userId,
                ["preferred_username"] = userId,
                ["roles"] = roles
            }
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}