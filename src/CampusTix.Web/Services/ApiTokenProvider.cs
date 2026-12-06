using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Web.Data;
using Microsoft.Extensions.Options;

namespace CampusTix.Web.Services;

public class ApiOptions
{
    public const string Section = "Api";
    public string BaseUrl { get; set; } = "http://localhost:5080";
    /// <summary>Shared secret proving to the API that this is the real MVC app. Key Vault / user-secrets only.</summary>
    public string ClientSecret { get; set; } = "";
}

/// <summary>
/// Step 2 of the token flow: exchanges the signed-in Identity user for a JWT from the API
/// and caches it in the session until shortly before it expires.
/// </summary>
public class ApiTokenProvider(IHttpClientFactory httpFactory, IHttpContextAccessor http, IOptions<ApiOptions> options, TimeProvider time)
{
    public const string AuthClientName = "campustix-auth";
    private const string TokenKey = "api.token";
    private const string ExpiryKey = "api.token.expires";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(2);

    /// <summary>Returns a valid JWT for the current user, or null if nobody is signed in.</summary>
    public async Task<string?> GetTokenAsync(CancellationToken ct = default)
    {
        var context = http.HttpContext;
        var user = context?.User;
        if (context is null || user?.Identity?.IsAuthenticated != true) return null;

        var session = context.Session;
        var cached = session.GetString(TokenKey);
        if (cached is not null
            && DateTime.TryParse(session.GetString(ExpiryKey), null, System.Globalization.DateTimeStyles.RoundtripKind, out var expires)
            && expires - time.GetUtcNow().UtcDateTime > RefreshMargin)
            return cached;

        var request = new TokenRequest
        {
            UserId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
            Email = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity.Name ?? "",
            DisplayName = user.FindFirstValue(AppClaimsFactory.DisplayNameClaim) ?? "",
            Roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList(),
        };
        var token = await RequestTokenAsync(request, ct);
        session.SetString(TokenKey, token.AccessToken);
        session.SetString(ExpiryKey, token.ExpiresAtUtc.ToString("O"));
        return token.AccessToken;
    }

    public void Clear() => http.HttpContext?.Session.Clear();

    private async Task<TokenResponse> RequestTokenAsync(TokenRequest request, CancellationToken ct)
    {
        var client = httpFactory.CreateClient(AuthClientName);
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/auth/token") { Content = JsonContent.Create(request) };
        message.Headers.Add("X-Client-Secret", options.Value.ClientSecret);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            throw new ApiException(response.StatusCode, "The booking service refused to issue a token. Check Api:ClientSecret on both apps.");
        return await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
               ?? throw new ApiException(response.StatusCode, "Empty token response.");
    }
}

/// <summary>Step 3 of the token flow: puts "Authorization: Bearer &lt;jwt&gt;" on every API call.</summary>
public class ApiTokenHandler(ApiTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await tokens.GetTokenAsync(ct);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, ct);
    }
}
