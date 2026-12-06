using CampusTix.Web.Models;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Web.Controllers;

/// <summary>"My bookings" with status, and cancellation (48h notice enforced by the API).</summary>
[Authorize]
public class BookingsController(ICampusTixApiClient api, CampusTime campus) : Controller
{
    public async Task<IActionResult> Index()
    {
        var all = await api.GetMyBookingsAsync();
        var now = campus.Now;
        return View(new MyBookingsViewModel
        {
            Upcoming = all.Where(b => b.End >= now).OrderBy(b => b.Start).ToList(),
            Past = all.Where(b => b.End < now).OrderByDescending(b => b.Start).ToList(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        try
        {
            var booking = await api.CancelBookingAsync(id);
            TempData["Success"] = $"Your booking for {booking.ResourceName} was cancelled.";
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
