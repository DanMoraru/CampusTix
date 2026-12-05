using System.Security.Claims;
using System.Text;
using CampusTix.Api.Models;
using CampusTix.Shared.Dtos;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CampusTix.Api.Services;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "campustix-api";
    public string Audience { get; set; } = "campustix-web";
    /// <summary>HMAC-SHA256 signing key, at least 32 characters. Lives in user-secrets / Key Vault, never in Git.</summary>
    public string Key { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 60;

    public SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(Key));
}

/// <summary>Claim names used in our tokens (short JWT names; inbound claim mapping is turned off).</summary>
public static class TixClaims
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
}

public interface ITokenService
{
    TokenResponse CreateToken(ApplicationUser user, IEnumerable<string> roles);
}

public class JwtTokenGenerator(IOptions<JwtOptions> options, TimeProvider time) : ITokenService
{
    private readonly JwtOptions _opt = options.Value;

    public TokenResponse CreateToken(ApplicationUser user, IEnumerable<string> roles)
    {
        var roleList = roles.Distinct().ToList();
        var displayName = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? "" : user.DisplayName;
        var claims = new List<Claim>
        {
            new(TixClaims.UserId, user.Id),
            new(TixClaims.Email, user.Email ?? ""),
            new(TixClaims.Name, displayName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        claims.AddRange(roleList.Select(r => new Claim(TixClaims.Role, r)));

        var now = time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_opt.LifetimeMinutes);

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _opt.Issuer,
            Audience = _opt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(_opt.SigningKey(), SecurityAlgorithms.HmacSha256),
        });

        return new TokenResponse
        {
            AccessToken = token,
            ExpiresAtUtc = expires,
            UserId = user.Id,
            Email = user.Email ?? "",
            DisplayName = displayName,
            Roles = roleList,
        };
    }
}

public static class ClaimsPrincipalExtensions
{
    public static CurrentUser ToCurrentUser(this ClaimsPrincipal user) => new(
        user.FindFirstValue(TixClaims.UserId) ?? throw new InvalidOperationException("Token has no subject."),
        user.FindFirstValue(TixClaims.Email) ?? "",
        user.FindFirstValue(TixClaims.Name) ?? "",
        user.IsInRole(CampusTix.Shared.Roles.Admin));
}
