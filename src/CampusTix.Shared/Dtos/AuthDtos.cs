using System.ComponentModel.DataAnnotations;

namespace CampusTix.Shared.Dtos;

/// <summary>Body of POST /api/auth/token: the user's credentials, checked by ASP.NET Identity in the API.</summary>
public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

/// <summary>Body of POST /api/auth/register: creates a Member account.</summary>
public class RegisterRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string DisplayName { get; set; } = "";

    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = "";
}

/// <summary>A signed JWT plus who it belongs to, so the MVC app can build its sign-in cookie.</summary>
public class TokenResponse
{
    public string AccessToken { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public string UserId { get; set; } = "";
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public List<string> Roles { get; set; } = [];
}
