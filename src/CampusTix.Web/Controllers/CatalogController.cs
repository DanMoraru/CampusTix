using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Web.Models;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Web.Controllers;

/// <summary>Member flow: browse/search/filter, event page (buy tickets), hall page (request a rental).</summary>
[Authorize]
public class CatalogController(ICampusTixApiClient api, CampusTime campus) : Controller
{
    public async Task<IActionResult> Index(BrowseViewModel filter)
    {
        int? categoryId = int.TryParse(filter.Show, out var c) ? c : null;
        ResourceKind? kind = filter.Show switch
        {
            "events" => ResourceKind.Event,
            "halls" => ResourceKind.Hall,
            _ when categoryId is not null => ResourceKind.Event,
            _ => null,
        };

        filter.Categories = await api.GetCategoriesAsync();
        filter.Results = await api.GetResourcesAsync(filter.Q, categoryId, kind, filter.Date);
        return View(filter);
    }

    [HttpGet]
    public async Task<IActionResult> Event(int id)
    {
        var ev = await api.GetEventAsync(id);
        if (ev is null) return NotFound();
        return View(new EventPageViewModel { Event = ev });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Event(int id, EventPageViewModel model)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var booking = await api.BookTicketsAsync(new TicketBookingRequest { EventId = id, Quantity = model.Quantity });
                TempData["Success"] = $"Booked {booking.Quantity} ticket(s) for {booking.ResourceName}. See you there!";
                return RedirectToAction("Index", "Bookings");
            }
            catch (ApiException ex) when (ex.IsUserError)
            {
                // 409 = sold out / not enough seats (conflict prevention in the API)
                ModelState.AddModelError("", ex.Message);
            }
        }

        var ev = await api.GetEventAsync(id);
        if (ev is null) return NotFound();
        model.Event = ev;
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Hall(int id, DateOnly? date)
    {
        var day = date ?? DateOnly.FromDateTime(campus.Today.AddDays(1));
        var schedule = await api.GetHallScheduleAsync(id, day.ToDateTime(TimeOnly.MinValue));
        if (schedule is null) return NotFound();
        return View(new HallPageViewModel { Schedule = schedule, Form = new RentalForm { HallId = id, Date = day } });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Hall(int id, [Bind(Prefix = "Form")] RentalForm form)
    {
        form.HallId = id;
        if (form.EndTime <= form.StartTime)
            ModelState.AddModelError("Form.EndTime", "The end time must be after the start time.");

        if (ModelState.IsValid)
        {
            try
            {
                var booking = await api.RequestHallAsync(new HallRentalRequest
                {
                    HallId = id,
                    Start = form.Date.ToDateTime(form.StartTime),
                    End = form.Date.ToDateTime(form.EndTime),
                    Purpose = form.Purpose,
                });
                TempData["Success"] = $"Request sent for {booking.ResourceName}. An admin will approve or reject it soon.";
                return RedirectToAction("Index", "Bookings");
            }
            catch (ApiException ex) when (ex.IsUserError)
            {
                // 409 = the slot overlaps an event or an approved rental
                ModelState.AddModelError("", ex.Message);
            }
        }

        var schedule = await api.GetHallScheduleAsync(id, form.Date.ToDateTime(TimeOnly.MinValue));
        if (schedule is null) return NotFound();
        return View(new HallPageViewModel { Schedule = schedule, Form = form });
    }
}
