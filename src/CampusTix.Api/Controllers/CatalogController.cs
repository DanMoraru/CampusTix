using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Api.Controllers
{
    /// <summary>Read-only catalog for signed-in members: events, halls, categories, hall schedules.</summary>
    [ApiController]
    [Route("api")]
    [Authorize]
    public class CatalogController : ControllerBase
    {
        private readonly IRepository<Category> categories;
        private readonly IRepository<Event> events;
        private readonly IRepository<Hall> halls;
        private readonly IRepository<Booking> bookings;
        private readonly IClock clock;

        public CatalogController(IRepository<Category> categoryRepo, IRepository<Event> eventRepo,
            IRepository<Hall> hallRepo, IRepository<Booking> bookingRepo, IClock clock)
        {
            categories = categoryRepo;
            events = eventRepo;
            halls = hallRepo;
            bookings = bookingRepo;
            this.clock = clock;
        }

        [HttpGet("categories")]
        public async Task<List<CategoryDto>> Categories()
        {
            var list = await categories.ListAsync(new QueryOptions<Category> { OrderBy = c => c.Name });
            return list.Select(c => new CategoryDto { Id = c.Id, Name = c.Name }).ToList();
        }

        /// <summary>
        /// Browse page. Filters: free-text <paramref name="q"/>, <paramref name="categoryId"/> (events only),
        /// <paramref name="kind"/> (Event / Hall) and <paramref name="date"/> (events on that day; halls show
        /// how many hours are already taken that day).
        /// </summary>
        [HttpGet("resources")]
        public async Task<List<ResourceSummaryDto>> Resources(string? q, int? categoryId, ResourceKind? kind, DateTime? date)
        {
            var now = clock.Now;
            var term = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
            DateTime? day = date?.Date;
            DateTime? dayEnd = day?.AddDays(1);
            var results = new List<ResourceSummaryDto>();

            if (kind is null || kind == ResourceKind.Event)
            {
                // Each filter is skipped when its value is null.
                var eventList = await events.ListAsync(new QueryOptions<Event>
                {
                    Includes = Mapping.EventIncludes,
                    Where = e => e.IsActive && e.EndsAt > now
                        && (term == null || e.Title.Contains(term) || e.Description.Contains(term) || e.Hall!.Name.Contains(term))
                        && (categoryId == null || e.CategoryId == categoryId)
                        && (day == null || (e.StartsAt < dayEnd && e.EndsAt > day)),
                    OrderBy = e => e.StartsAt,
                });

                foreach (var e in eventList.Select(ev => ev.ToDto()))
                {
                    results.Add(new ResourceSummaryDto
                    {
                        Kind = ResourceKind.Event,
                        Id = e.Id,
                        Name = e.Title,
                        CategoryName = e.CategoryName,
                        Venue = e.HallName,
                        StartsAt = e.StartsAt,
                        EndsAt = e.EndsAt,
                        Capacity = e.Capacity,
                        SeatsLeft = e.SeatsLeft,
                        Price = e.Price,
                    });
                }
            }

            // Halls have no event category, so a category filter means "events only".
            if ((kind is null || kind == ResourceKind.Hall) && categoryId is null)
            {
                var hallList = await halls.ListAsync(new QueryOptions<Hall>
                {
                    Where = h => h.IsActive
                        && (term == null || h.Name.Contains(term) || h.Location.Contains(term) || h.Description.Contains(term)),
                    OrderBy = h => h.Name,
                });

                foreach (var h in hallList)
                {
                    double? hoursTaken = null;
                    if (day is not null)
                    {
                        var busy = await BusySlotsAsync(h.Id, day.Value);
                        hoursTaken = busy.Sum(s => (Clip(s.End, day.Value) - Clip(s.Start, day.Value)).TotalHours);
                    }

                    results.Add(new ResourceSummaryDto
                    {
                        Kind = ResourceKind.Hall,
                        Id = h.Id,
                        Name = h.Name,
                        CategoryName = "Halls",
                        Venue = h.Location,
                        Capacity = h.Capacity,
                        HourlyRate = h.HourlyRate,
                        HoursBookedOnDate = hoursTaken,
                    });
                }
            }

            return results;
        }

        [HttpGet("events/{id:int}")]
        public async Task<ActionResult<EventDto>> Event(int id)
        {
            var ev = await events.GetAsync(new QueryOptions<Event>
            {
                Includes = Mapping.EventIncludes,
                Where = e => e.Id == id && e.IsActive,
            });
            if (ev == null) return NotFound();
            return ev.ToDto();
        }

        [HttpGet("halls")]
        public async Task<List<HallDto>> Halls()
        {
            var list = await halls.ListAsync(new QueryOptions<Hall> { Where = h => h.IsActive, OrderBy = h => h.Name });
            return list.Select(h => h.ToDto()).ToList();
        }

        [HttpGet("halls/{id:int}")]
        public async Task<ActionResult<HallDto>> Hall(int id)
        {
            var hall = await halls.GetAsync(new QueryOptions<Hall> { Where = h => h.Id == id && h.IsActive });
            if (hall == null) return NotFound();
            return hall.ToDto();
        }

        /// <summary>What is already occupying a hall on a given day (events + approved rentals).</summary>
        [HttpGet("halls/{id:int}/schedule")]
        public async Task<ActionResult<HallScheduleDto>> Schedule(int id, DateTime? date)
        {
            var hall = await halls.GetAsync(new QueryOptions<Hall> { Where = h => h.Id == id && h.IsActive });
            if (hall == null) return NotFound();
            var day = (date ?? clock.Now).Date;
            return new HallScheduleDto { Hall = hall.ToDto(), Date = day, Busy = await BusySlotsAsync(id, day) };
        }

        private async Task<List<BusySlotDto>> BusySlotsAsync(int hallId, DateTime day)
        {
            var next = day.AddDays(1);
            var hallEvents = await events.ListAsync(new QueryOptions<Event>
            {
                Where = e => e.HallId == hallId && e.IsActive && e.StartsAt < next && e.EndsAt > day,
            });
            var rentals = await bookings.ListAsync(new QueryOptions<Booking>
            {
                Where = b => b.Type == BookingType.HallRental && b.HallId == hallId && b.Status == BookingStatus.Approved
                             && b.Start < next && b.End > day,
            });

            return hallEvents.Select(e => new BusySlotDto { Start = e.StartsAt, End = e.EndsAt, Label = e.Title })
                .Concat(rentals.Select(b => new BusySlotDto { Start = b.Start, End = b.End, Label = "Private rental" }))
                .OrderBy(s => s.Start)
                .ToList();
        }

        private static DateTime Clip(DateTime t, DateTime day) =>
            t < day ? day : t > day.AddDays(1) ? day.AddDays(1) : t;
    }
}
