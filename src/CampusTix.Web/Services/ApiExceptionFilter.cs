using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace CampusTix.Web.Services;

/// <summary>
/// Last line of defence for API failures that a controller did not handle itself:
/// 401 → sign out and go to login (the JWT expired), 403 → access denied, 404 → not-found page,
/// anything else → friendly error page (details go to the logs / Application Insights).
/// </summary>
public class ApiExceptionFilter(ILogger<ApiExceptionFilter> log) : IAsyncExceptionFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        var http = context.HttpContext;
        switch (context.Exception)
        {
            case ApiException { Status: HttpStatusCode.Unauthorized }:
                await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                context.Result = new RedirectToActionResult("Login", "Account",
                    new { area = "", returnUrl = http.Request.Path + http.Request.QueryString });
                break;
            case ApiException { Status: HttpStatusCode.Forbidden }:
                context.Result = new RedirectToActionResult("AccessDenied", "Account", new { area = "" });
                break;
            case ApiException { Status: HttpStatusCode.NotFound }:
                context.Result = new NotFoundResult();
                break;
            case ApiException ex:
                log.LogError(ex, "API call failed with {Status}", ex.Status);
                context.Result = ServiceError(context, ex.Message);
                break;
            case HttpRequestException or TaskCanceledException:
                log.LogError(context.Exception, "Booking API unreachable");
                context.Result = ServiceError(context, "The booking service is not reachable right now. Please try again in a minute.");
                break;
            default:
                return;
        }
        context.ExceptionHandled = true;
    }

    private static ViewResult ServiceError(ExceptionContext context, string message) => new()
    {
        ViewName = "ServiceError",
        ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), context.ModelState) { ["Message"] = message },
    };
}
