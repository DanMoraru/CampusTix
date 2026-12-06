using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Web.Models;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)] // the API enforces the same role on /api/admin/*
public abstract class AdminControllerBase : Controller;

/// <summary>Admin home: pending hall rentals to approve/reject, plus quick stats.</summary>
public class DashboardController(ICampusTixApiClient api, CampusTime campus) : AdminControllerBase
{
    public async Task<IActionResult> Index()
    {
        var pending = await api.AdminGetPendingAsync();
        var events = await api.AdminGetEventsAsync();
        var halls = await api.AdminGetHallsAsync();
        var month = await api.AdminGetBookingsAsync(campus.Today, BookingType.Ticket, BookingStatus.Approved);
        var upcoming = events.Where(e => e.IsActive && e.EndsAt >= campus.Now).OrderBy(e => e.StartsAt).ToList();
        return View(new DashboardViewModel
        {
            Pending = pending,
            UpcomingEventCount = upcoming.Count,
            UpcomingEvents = upcoming.Take(5).ToList(),
            HallCount = halls.Count(h => h.IsActive),
            TicketsThisMonth = month.Sum(b => b.Quantity),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, string? note)
    {
        try
        {
            var b = await api.AdminApproveAsync(id, note);
            TempData["Success"] = $"Approved {b.UserName}'s request for {b.ResourceName}.";
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            // 409: approving would double-book the hall
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? note)
    {
        try
        {
            var b = await api.AdminRejectAsync(id, note);
            TempData["Success"] = $"Rejected {b.UserName}'s request for {b.ResourceName}.";
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}

public class EventsController(ICampusTixApiClient api, CampusTime campus) : AdminControllerBase
{
    public async Task<IActionResult> Index() => View(await api.AdminGetEventsAsync());

    public async Task<IActionResult> Create()
    {
        var start = campus.Today.AddDays(7).AddHours(19);
        return View("Form", await WithLists(new EventFormViewModel
        {
            Event = new EventUpsertDto { StartsAt = start, EndsAt = start.AddHours(2), Capacity = 100 },
        }));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Create(EventFormViewModel model) => Save(null, model);

    public async Task<IActionResult> Edit(int id)
    {
        var ev = await api.AdminGetEventAsync(id);
        if (ev is null) return NotFound();
        return View("Form", await WithLists(new EventFormViewModel
        {
            Id = id,
            TicketsSold = ev.TicketsSold,
            Event = new EventUpsertDto
            {
                Title = ev.Title, Description = ev.Description, CategoryId = ev.CategoryId, HallId = ev.HallId,
                StartsAt = ev.StartsAt, EndsAt = ev.EndsAt, Capacity = ev.Capacity, Price = ev.Price, IsActive = ev.IsActive,
            },
        }));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, EventFormViewModel model) => Save(id, model);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            await api.AdminDeleteEventAsync(id);
            TempData["Success"] = "Event deleted.";
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Save(int? id, EventFormViewModel model)
    {
        model.Id = id;
        if (model.Event.EndsAt <= model.Event.StartsAt)
            ModelState.AddModelError("Event.EndsAt", "The event must end after it starts.");

        if (ModelState.IsValid)
        {
            try
            {
                var saved = id is null
                    ? await api.AdminCreateEventAsync(model.Event)
                    : await api.AdminUpdateEventAsync(id.Value, model.Event);
                TempData["Success"] = $"Saved \"{saved.Title}\".";
                return RedirectToAction(nameof(Index));
            }
            catch (ApiException ex) when (ex.IsUserError)
            {
                ModelState.AddModelError("", ex.Message); // e.g. 409: the hall is taken at that time
            }
        }
        return View("Form", await WithLists(model));
    }

    private async Task<EventFormViewModel> WithLists(EventFormViewModel model)
    {
        model.Categories = await api.GetCategoriesAsync();
        model.Halls = await api.AdminGetHallsAsync();
        return model;
    }
}

public class HallsController(ICampusTixApiClient api) : AdminControllerBase
{
    public async Task<IActionResult> Index() => View(await api.AdminGetHallsAsync());

    public IActionResult Create() => View("Form", new HallFormViewModel { Hall = new HallUpsertDto { Capacity = 50, HourlyRate = 30 } });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Create(HallFormViewModel model) => Save(null, model);

    public async Task<IActionResult> Edit(int id)
    {
        var h = await api.AdminGetHallAsync(id);
        if (h is null) return NotFound();
        return View("Form", new HallFormViewModel
        {
            Id = id,
            Hall = new HallUpsertDto
            {
                Name = h.Name, Description = h.Description, Location = h.Location,
                Capacity = h.Capacity, HourlyRate = h.HourlyRate, IsActive = h.IsActive,
            },
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(int id, HallFormViewModel model) => Save(id, model);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            await api.AdminDeleteHallAsync(id);
            TempData["Success"] = "Hall deleted.";
        }
        catch (ApiException ex) when (ex.IsUserError)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Save(int? id, HallFormViewModel model)
    {
        model.Id = id;
        if (ModelState.IsValid)
        {
            try
            {
                var saved = id is null
                    ? await api.AdminCreateHallAsync(model.Hall)
                    : await api.AdminUpdateHallAsync(id.Value, model.Hall);
                TempData["Success"] = $"Saved {saved.Name}.";
                return RedirectToAction(nameof(Index));
            }
            catch (ApiException ex) when (ex.IsUserError)
            {
                ModelState.AddModelError("", ex.Message);
            }
        }
        return View("Form", model);
    }
}

/// <summary>Monthly calendar of every booking (tickets and rentals, all statuses).</summary>
public class CalendarController(ICampusTixApiClient api, CampusTime campus) : AdminControllerBase
{
    public async Task<IActionResult> Index(string? month, BookingType? type)
    {
        var first = DateTime.TryParseExact(month, "yyyy-MM", null, System.Globalization.DateTimeStyles.None, out var m)
            ? m
            : new DateTime(campus.Today.Year, campus.Today.Month, 1);
        return View(new CalendarViewModel
        {
            Month = first,
            Type = type,
            Today = campus.Today,
            Bookings = await api.AdminGetBookingsAsync(first, type),
        });
    }
}
