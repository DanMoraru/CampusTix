using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Api.Controllers;

/// <summary>
/// Token flow, step 1: the MVC app posts the user's email + password here. ASP.NET Identity
/// checks them against the hashed password in the database and the API returns a signed JWT
/// carrying the user's id and roles. The MVC app stores that JWT in its sign-in cookie and
/// sends it as "Authorization: Bearer ..." on every later call.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController(UserManager<ApplicationUser> users, ITokenService tokens, ILogger<AuthController> log) : ControllerBase
{
    [HttpPost("token")]
    [AllowAnonymous]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Token(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            log.LogWarning("Failed sign-in for unknown account {Email}", request.Email);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: "Wrong email or password.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            log.LogWarning("Sign-in refused for locked-out account {UserId}", user.Id);
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Account locked",
                detail: "Too many failed attempts. Try again in a few minutes.");
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user); // counts towards lockout
            log.LogWarning("Failed sign-in (wrong password) for {UserId}", user.Id);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: "Wrong email or password.");
        }

        await users.ResetAccessFailedCountAsync(user);
        log.LogInformation("User {UserId} signed in", user.Id);
        return tokens.CreateToken(user, await users.GetRolesAsync(user));
    }

    /// <summary>Self-registration. New accounts are always Members (admins are seeded).</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TokenResponse>> Register(RegisterRequest request)
    {
        var user = new ApplicationUser
        {
            UserName = request.Email,
            Email = request.Email,
            DisplayName = request.DisplayName.Trim(),
        };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Registration failed",
                detail: string.Join(" ", result.Errors.Select(e => e.Description)));

        await users.AddToRoleAsync(user, Roles.Member);
        log.LogInformation("New member {UserId} registered", user.Id);
        return tokens.CreateToken(user, [Roles.Member]);
    }

    /// <summary>Echoes the caller's identity — handy for checking a token in Swagger/Postman.</summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var u = User.ToCurrentUser();
        return Ok(new { u.Id, u.Email, u.Name, Roles = User.FindAll(TixClaims.Role).Select(c => c.Value) });
    }
}
