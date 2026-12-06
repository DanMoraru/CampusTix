using System.Net;
using CampusTix.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CampusTix.Web.Services;

/// <summary>
/// Last line of defence for API failures that a controller did not handle itself:
/// 401 → sign out and go to login, 403 → access denied, 404 → not-found page,
/// anything else → friendly error page (the details go to the logs / App Insights).
/// </summary>
public class ApiExceptionFilter(SignInManager<ApplicationUser> signIn, ApiTokenProvider tokens, ILogger<ApiExceptionFilter> log)
    : IAsyncExceptionFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        switch (context.Exception)
        {
            case ApiException { Status: HttpStatusCode.Unauthorized }:
                tokens.Clear();
                await signIn.SignOutAsync();
                context.Result = new RedirectToActionResult("Login", "Account",
                    new { area = "", returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString });
                break;
            case ApiException { Status: HttpStatusCode.Forbidden }:
                context.Result = new RedirectToActionResult("AccessDenied", "Account", new { area = "" });
                break;
            case ApiException { Status: HttpStatusCode.NotFound }:
                context.Result = new NotFoundResult();
                break;
            case ApiException ex:
                log.LogError(ex, "API call failed with {Status}", ex.Status);
                context.Result = new ViewResult { ViewName = "ServiceError", ViewData = NewViewData(context, ex.Message) };
                break;
            case HttpRequestException or TaskCanceledException:
                log.LogError(context.Exception, "Booking API unreachable");
                context.Result = new ViewResult
                {
                    ViewName = "ServiceError",
                    ViewData = NewViewData(context, "The booking service is not reachable right now. Please try again in a minute."),
                };
                break;
            default:
                return;
        }
        context.ExceptionHandled = true;
    }

    private static Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary NewViewData(ExceptionContext context, string message) =>
        new(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), context.ModelState) { ["Message"] = message };
}
