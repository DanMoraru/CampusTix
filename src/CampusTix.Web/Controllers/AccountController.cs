using System.Net;
using CampusTix.Shared.Dtos;
using CampusTix.Web.Models;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Web.Controllers;

/// <summary>
/// Sign-in goes through the API: the API checks the password with ASP.NET Identity and returns
/// a JWT; this controller stores it in the sign-in cookie. The MVC app has no user database.
/// </summary>
public class AccountController(ICampusTixApiClient api) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) =>
        View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        try
        {
            var token = await api.LoginAsync(new LoginRequest { Email = model.Email, Password = model.Password });
            await CookieSignIn.SignInAsync(HttpContext, token, model.RememberMe);
            return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : Url.Action("Index", "Catalog")!);
        }
        catch (ApiException ex) when (ex.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
        {
            ModelState.AddModelError("", ex.Status == HttpStatusCode.Unauthorized ? "Wrong email or password." : ex.Message);
            return View(model);
        }
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        try
        {
            var token = await api.RegisterAsync(new RegisterRequest
            {
                DisplayName = model.DisplayName, Email = model.Email, Password = model.Password,
            });
            await CookieSignIn.SignInAsync(HttpContext, token, persistent: false);
            TempData["Success"] = $"Welcome to CampusTix, {token.DisplayName}!";
            return RedirectToAction("Index", "Catalog");
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            ModelState.AddModelError("", ex.Message); // e.g. email already taken, weak password
            return View(model);
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();
}
