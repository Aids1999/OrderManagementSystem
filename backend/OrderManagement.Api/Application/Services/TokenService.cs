using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace OrderManagement.Api.Application.Services;

public sealed class TokenService
{
    private const string Issuer = "OrderManagement.Api";
    private const string Audience = "OrderManagement.Client";
    private readonly SymmetricSecurityKey key;

    public TokenService(string secret)
    {
        // Ключ существует только на сервере. Браузер получает готовый токен.
        var bytes = Convert.FromBase64String(secret);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Для JwtKey нужно минимум 32 случайных байта");
        key = new SymmetricSecurityKey(bytes);
    }

    public string Create(UserResponse user)
    {
        // В токене есть только номер и роль. Пароль и его хеш сюда не попадают.
        var claims = new[]
        {
            new Claim("sub", user.Id.ToString()),
            new Claim("role", user.Role)
        };

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public TokenValidationParameters ValidationRules() => new()
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        NameClaimType = "sub",
        RoleClaimType = "role"
    };
}
