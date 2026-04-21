using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace HAL.Api.Infrastructure
{
    public static class JwtHelper
    {
        public const string SecretKey = "HAL-SECRET-KEY-2026-BIOMETRIC-SYSTEM";
        private const int ExpiryHours = 8;

        private static SymmetricSecurityKey GetKey() =>
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SecretKey));

        /// <summary>
        /// Generates a signed JWT token for the given username.
        /// </summary>
        public static (string token, DateTime expiresAt) GenerateToken(string username)
        {
            var expiresAt = DateTime.UtcNow.AddHours(ExpiryHours);
            var handler = new JwtSecurityTokenHandler();
            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Name, username),
                    new Claim(ClaimTypes.Role, "admin"),
                }),
                Expires = expiresAt,
                SigningCredentials = new SigningCredentials(GetKey(), SecurityAlgorithms.HmacSha256Signature)
            };
            var token = handler.CreateToken(descriptor);
            return (handler.WriteToken(token), expiresAt);
        }

        /// <summary>
        /// Validates a JWT token and returns the ClaimsPrincipal if valid, or null if invalid/expired.
        /// </summary>
        public static ClaimsPrincipal ValidateToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return null;

            try
            {
                var handler = new JwtSecurityTokenHandler();
                var principal = handler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    IssuerSigningKey = GetKey(),
                    ClockSkew = TimeSpan.Zero
                }, out _);
                return principal;
            }
            catch
            {
                return null;
            }
        }
    }
}
