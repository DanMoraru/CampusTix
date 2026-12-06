using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Api.Controllers
{
    /// <summary>Member flow: book tickets, request hall rentals, list and cancel my bookings.</summary>
    [ApiController]
    [Route("api/bookings")]
    [Authorize]
    public class BookingsController : ControllerBase
    {
        private readonly IRepository<Booking> repository;
        private readonly IBookingService bookingService;
        private readonly IClock clock;

        public BookingsController(IRepository<Booking> repository, IBookingService bookingService, IClock clock)
        {
            this.repository = repository;
            this.bookingService = bookingService;
            this.clock = clock;
        }

        [HttpGet("mine")]
        public async Task<List<BookingDto>> Mine()
        {
            var me = User.ToCurrentUser();
            var list = await repository.ListAsync(new QueryOptions<Booking>
            {
                Includes = Mapping.BookingIncludes,
                Where = b => b.UserId == me.Id,
                OrderBy = b => b.Start,
                OrderByDescending = true,
            });
            var now = clock.Now;
            return list.Select(b => b.ToDto(now)).ToList();
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<BookingDto>> Get(int id)
        {
            var me = User.ToCurrentUser();
            var booking = await repository.GetAsync(new QueryOptions<Booking>
            {
                Includes = Mapping.BookingIncludes,
                Where = b => b.Id == id,
            });
            // Someone else's booking looks exactly like a missing one (unless you are an admin).
            if (booking == null || (booking.UserId != me.Id && !me.IsAdmin)) return NotFound();
            return booking.ToDto(clock.Now);
        }

        /// <summary>Buy tickets. 201 on success, 409 if there are not enough seats left.</summary>
        [HttpPost("tickets")]
        [ProducesResponseType<BookingDto>(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<BookingDto>> BookTickets(TicketBookingRequest request)
        {
            var booking = await bookingService.BookTicketsAsync(User.ToCurrentUser(), request.EventId, request.Quantity);
            return CreatedAtAction(nameof(Get), new { id = booking.Id }, booking.ToDto(clock.Now));
        }

        /// <summary>Request a hall. 201 (Pending) on success, 409 if the slot overlaps an event or approved rental.</summary>
        [HttpPost("rentals")]
        [ProducesResponseType<BookingDto>(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<BookingDto>> RequestHall(HallRentalRequest request)
        {
            var booking = await bookingService.RequestHallAsync(User.ToCurrentUser(), request);
            return CreatedAtAction(nameof(Get), new { id = booking.Id }, booking.ToDto(clock.Now));
        }

        /// <summary>Cancel my booking (only with at least 48 hours' notice).</summary>
        [HttpPost("{id:int}/cancel")]
        public async Task<BookingDto> Cancel(int id)
        {
            var booking = await bookingService.CancelAsync(User.ToCurrentUser(), id);
            return booking.ToDto(clock.Now);
        }
    }
}
