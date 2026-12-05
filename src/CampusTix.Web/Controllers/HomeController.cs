using System.Diagnostics;
using CampusTix.Shared;
using CampusTix.Web.Models;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Web.Controllers;

public class HomeController(ICampusTixApiClient api) : Controller
{
    public async Task<IActionResult> Index()
    {
        if (User.Identity?.IsAuthenticated != true) return View(new List<CampusTix.Shared.Dtos.ResourceSummaryDto>());
        var upcoming = (await api.GetResourcesAsync(null, null, ResourceKind.Event, null)).Take(6).ToList();
        return View(upcoming);
    }

    [Route("Home/Status/{code:int}")]
    public IActionResult Status(int code)
    {
        ViewData["Code"] = code;
        return View("Status");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
