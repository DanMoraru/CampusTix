using System.Net.Http.Headers;
using System.Security.Claims;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CampusTix.Web.Services;

public class ApiOptions
{
    public const string Section = "Api";
    public string BaseUrl { get; set; } = "http://localhost:5080";
}

/// <summary>Claim types the MVC cookie carries.</summary>
public static class WebClaims
{
    public const string DisplayName = "display_name";
    public const string AccessTokenName = "access_token";
}

/// <summary>Reads the current user's API token (JWT). Abstracted so the handler can be unit-tested.</summary>
public interface IAccessTokenAccessor
{
    Task<string?> GetAccessTokenAsync();
}

/// <summary>The JWT lives inside the encrypted sign-in cookie (AuthenticationProperties tokens).</summary>
public class CookieAccessTokenAccessor(IHttpContextAccessor http) : IAccessTokenAccessor
{
    public async Task<string?> GetAccessTokenAsync() =>
        http.HttpContext is { } ctx ? await ctx.GetTokenAsync(WebClaims.AccessTokenName) : null;
}

/// <summary>Token flow, step 3: puts "Authorization: Bearer &lt;jwt&gt;" on every API call.</summary>
public class ApiTokenHandler(IAccessTokenAccessor tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await tokens.GetAccessTokenAsync();
        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, ct);
    }
}

/// <summary>
/// Token flow, step 2: turns the API's <see cref="TokenResponse"/> into the MVC sign-in cookie.
/// The cookie carries the user's id, email, display name and roles (so [Authorize(Roles = "Admin")]
/// works in MVC) plus the JWT itself, and expires when the JWT does.
/// </summary>
public static class CookieSignIn
{
    public static ClaimsPrincipal ToPrincipal(TokenResponse token)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, token.UserId),
            new(ClaimTypes.Name, token.Email),
            new(ClaimTypes.Email, token.Email),
            new(WebClaims.DisplayName, token.DisplayName),
        };
        claims.AddRange(token.Roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static Task SignInAsync(HttpContext http, TokenResponse token, bool persistent)
    {
        var props = new AuthenticationProperties
        {
            IsPersistent = persistent,
            ExpiresUtc = DateTime.SpecifyKind(token.ExpiresAtUtc, DateTimeKind.Utc),
            AllowRefresh = false, // the cookie must not outlive the JWT inside it
        };
        props.StoreTokens([new AuthenticationToken { Name = WebClaims.AccessTokenName, Value = token.AccessToken }]);
        return http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ToPrincipal(token), props);
    }
}
