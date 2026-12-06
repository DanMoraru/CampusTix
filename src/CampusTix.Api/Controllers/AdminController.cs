using System.Globalization;
using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Api.Controllers
{
    /// <summary>Admin flow: event + hall CRUD, approve/reject rentals, monthly booking calendar.</summary>
    [ApiController]
    [Route("api/admin")]
    [Authorize(Roles = Roles.Admin)]
    public class AdminController : ControllerBase
    {
        private readonly IRepository<Event> events;
        private readonly IRepository<Hall> halls;
        private readonly IRepository<Booking> bookingRepo;
        private readonly IBookingService bookingService;
        private readonly IClock clock;
        private readonly ILogger<AdminController> log;

        public AdminController(IRepository<Event> eventRepo, IRepository<Hall> hallRepo, IRepository<Booking> bookingRepo,
            IBookingService bookingService, IClock clock, ILogger<AdminController> log)
        {
            events = eventRepo;
            halls = hallRepo;
            this.bookingRepo = bookingRepo;
            this.bookingService = bookingService;
            this.clock = clock;
            this.log = log;
        }

        // ------------------------------------------------------------------ events

        [HttpGet("events")]
        public async Task<List<EventDto>> Events()
        {
            var list = await events.ListAsync(new QueryOptions<Event>
            {
                Includes = Mapping.EventIncludes,
                OrderBy = e => e.StartsAt,
                OrderByDescending = true,
            });
            return list.Select(e => e.ToDto()).ToList();
        }

        [HttpGet("events/{id:int}")]
        public async Task<ActionResult<EventDto>> GetEvent(int id)
        {
            var ev = await LoadEventAsync(id);
            if (ev == null) return NotFound();
            return ev.ToDto();
        }

        /// <summary>Create an event. 409 if its hall is already taken at that time.</summary>
        [HttpPost("events")]
        public async Task<ActionResult<EventDto>> CreateEvent(EventUpsertDto dto)
        {
            var saved = await bookingService.SaveEventAsync(null, dto);
            var ev = await LoadEventAsync(saved.Id);
            return CreatedAtAction(nameof(GetEvent), new { id = saved.Id }, ev!.ToDto());
        }

        [HttpPut("events/{id:int}")]
        public async Task<ActionResult<EventDto>> UpdateEvent(int id, EventUpsertDto dto)
        {
            await bookingService.SaveEventAsync(id, dto);
            var ev = await LoadEventAsync(id);
            return ev!.ToDto();
        }

        [HttpDelete("events/{id:int}")]
        public async Task<IActionResult> DeleteEvent(int id)
        {
            var ev = await events.GetAsync(id);
            if (ev == null) return NotFound();
            if (await bookingRepo.AnyAsync(b => b.EventId == id))
                throw BookingException.Conflict("This event has bookings. Deactivate it instead of deleting it.");

            events.Delete(ev);
            await events.SaveAsync();
            log.LogInformation("Admin {AdminId} deleted event {EventId} \"{Title}\"", User.ToCurrentUser().Id, id, ev.Title);
            return NoContent();
        }

        // ------------------------------------------------------------------ halls

        [HttpGet("halls")]
        public async Task<List<HallDto>> Halls()
        {
            var list = await halls.ListAsync(new QueryOptions<Hall> { OrderBy = h => h.Name });
            return list.Select(h => h.ToDto()).ToList();
        }

        [HttpGet("halls/{id:int}")]
        public async Task<ActionResult<HallDto>> GetHall(int id)
        {
            var hall = await halls.GetAsync(id);
            if (hall == null) return NotFound();
            return hall.ToDto();
        }

        [HttpPost("halls")]
        public async Task<ActionResult<HallDto>> CreateHall(HallUpsertDto dto)
        {
            await EnsureUniqueHallName(dto.Name, null);
            var hall = new Hall();
            Apply(hall, dto);
            halls.Insert(hall);
            await halls.SaveAsync();
            log.LogInformation("Admin {AdminId} created hall {HallId} \"{Name}\"", User.ToCurrentUser().Id, hall.Id, hall.Name);
            return CreatedAtAction(nameof(GetHall), new { id = hall.Id }, hall.ToDto());
        }

        [HttpPut("halls/{id:int}")]
        public async Task<ActionResult<HallDto>> UpdateHall(int id, HallUpsertDto dto)
        {
            var hall = await halls.GetAsync(id);
            if (hall == null) return NotFound();
            await EnsureUniqueHallName(dto.Name, id);

            var now = clock.Now;
            var upcoming = await events.ListAsync(new QueryOptions<Event>
            {
                Where = e => e.HallId == id && e.IsActive && e.EndsAt > now,
            });
            var biggestEvent = upcoming.Count == 0 ? 0 : upcoming.Max(e => e.Capacity);
            if (dto.Capacity < biggestEvent)
                throw BookingException.Invalid($"An upcoming event here has capacity {biggestEvent}; the hall cannot be smaller.");

            Apply(hall, dto);
            halls.Update(hall);
            await halls.SaveAsync();
            log.LogInformation("Admin {AdminId} updated hall {HallId} \"{Name}\"", User.ToCurrentUser().Id, hall.Id, hall.Name);
            return hall.ToDto();
        }

        [HttpDelete("halls/{id:int}")]
        public async Task<IActionResult> DeleteHall(int id)
        {
            var hall = await halls.GetAsync(id);
            if (hall == null) return NotFound();
            if (await events.AnyAsync(e => e.HallId == id) || await bookingRepo.AnyAsync(b => b.HallId == id))
                throw BookingException.Conflict("This hall has events or bookings. Deactivate it instead of deleting it.");

            halls.Delete(hall);
            await halls.SaveAsync();
            log.LogInformation("Admin {AdminId} deleted hall {HallId} \"{Name}\"", User.ToCurrentUser().Id, id, hall.Name);
            return NoContent();
        }

        // ------------------------------------------------------------------ bookings

        /// <summary>All bookings in a month (yyyy-MM, default: current month), for the admin calendar.</summary>
        [HttpGet("bookings")]
        public async Task<ActionResult<List<BookingDto>>> Bookings(string? month, BookingStatus? status, BookingType? type)
        {
            var now = clock.Now;
            DateTime first;
            if (string.IsNullOrEmpty(month))
                first = new DateTime(now.Year, now.Month, 1);
            else if (!DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out first))
                return BadRequest("month must look like 2026-12.");

            var next = first.AddMonths(1);
            var list = await bookingRepo.ListAsync(new QueryOptions<Booking>
            {
                Includes = Mapping.BookingIncludes,
                Where = b => b.Start < next && b.End > first
                    && (status == null || b.Status == status)
                    && (type == null || b.Type == type),
                OrderBy = b => b.Start,
            });
            return list.Select(b => b.ToDto(now)).ToList();
        }

        [HttpGet("bookings/pending")]
        public async Task<List<BookingDto>> Pending()
        {
            var list = await bookingRepo.ListAsync(new QueryOptions<Booking>
            {
                Includes = Mapping.BookingIncludes,
                Where = b => b.Type == BookingType.HallRental && b.Status == BookingStatus.Pending,
                OrderBy = b => b.Start,
            });
            var now = clock.Now;
            return list.Select(b => b.ToDto(now)).ToList();
        }

        /// <summary>Approve a pending rental. 409 if the hall was taken in the meantime.</summary>
        [HttpPost("bookings/{id:int}/approve")]
        public async Task<BookingDto> Approve(int id, ReviewRequest? review)
        {
            var booking = await bookingService.ApproveRentalAsync(id, User.ToCurrentUser(), review?.Note);
            return booking.ToDto(clock.Now);
        }

        [HttpPost("bookings/{id:int}/reject")]
        public async Task<BookingDto> Reject(int id, ReviewRequest? review)
        {
            var booking = await bookingService.RejectRentalAsync(id, User.ToCurrentUser(), review?.Note);
            return booking.ToDto(clock.Now);
        }

        // ------------------------------------------------------------------ helpers

        private Task<Event?> LoadEventAsync(int id) =>
            events.GetAsync(new QueryOptions<Event> { Includes = Mapping.EventIncludes, Where = e => e.Id == id });

        private async Task EnsureUniqueHallName(string name, int? id)
        {
            var trimmed = name.Trim();
            if (await halls.AnyAsync(h => h.Name == trimmed && h.Id != id))
                throw BookingException.Conflict($"A hall named \"{trimmed}\" already exists.");
        }

        private static void Apply(Hall hall, HallUpsertDto dto)
        {
            hall.Name = dto.Name.Trim();
            hall.Description = dto.Description?.Trim() ?? "";
            hall.Location = dto.Location.Trim();
            hall.Capacity = dto.Capacity;
            hall.HourlyRate = dto.HourlyRate;
            hall.IsActive = dto.IsActive;
        }
    }
}
