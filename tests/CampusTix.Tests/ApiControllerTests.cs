using System.Security.Claims;
using CampusTix.Api.Controllers;
using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CampusTix.Tests
{
    /// <summary>
    /// Unit tests for the API controllers. The repositories and the booking service are
    /// replaced with Moq mocks, so no database is involved: each test checks only what the
    /// controller does with the results it is given.
    /// </summary>
    public class ApiControllerTests
    {
        private readonly FakeClock clock = new FakeClock(TestData.Now);

        // ---------------------------------------------------------------- helpers

        /// <summary>A signed-in user, as the JWT middleware would build it.</summary>
        private static ClaimsPrincipal User(string id, string role)
        {
            var claims = new[]
            {
                new Claim(TixClaims.UserId, id),
                new Claim(TixClaims.Email, id + "@test.local"),
                new Claim(TixClaims.Name, id),
                new Claim(TixClaims.Role, role),
            };
            return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", TixClaims.Name, TixClaims.Role));
        }

        private static void SignIn(ControllerBase controller, ClaimsPrincipal user)
        {
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };
        }

        private static Booking Ticket(int id, string userId) => new Booking
        {
            Id = id,
            Type = BookingType.Ticket,
            Status = BookingStatus.Approved,
            UserId = userId,
            Quantity = 2,
            Start = TestData.Now.AddDays(5),
            End = TestData.Now.AddDays(5).AddHours(2),
            Event = new Event { Title = "Jazz Night", Hall = new Hall { Name = "Black Box" } },
        };

        // ---------------------------------------------------------------- BookingsController

        private BookingsController GetBookingsController(Mock<IRepository<Booking>> repo, Mock<IBookingService> service, string userId = "sam")
        {
            var controller = new BookingsController(repo.Object, service.Object, clock);
            SignIn(controller, User(userId, Roles.Member));
            return controller;
        }

        [Fact]
        public async Task BookTickets_WhenServiceSucceeds_Returns201WithTheBooking()
        {
            // Arrange
            var repo = new Mock<IRepository<Booking>>();
            var service = new Mock<IBookingService>();
            service.Setup(s => s.BookTicketsAsync(It.IsAny<CurrentUser>(), 4, 2)).ReturnsAsync(Ticket(7, "sam"));
            var controller = GetBookingsController(repo, service);

            // Act
            var result = await controller.BookTickets(new TicketBookingRequest { EventId = 4, Quantity = 2 });

            // Assert
            var created = Assert.IsType<CreatedAtActionResult>(result.Result);
            var dto = Assert.IsType<BookingDto>(created.Value);
            Assert.Equal(7, dto.Id);
            Assert.Equal("Jazz Night", dto.ResourceName);
        }

        [Fact]
        public async Task BookTickets_PassesTheSignedInUserToTheService()
        {
            var repo = new Mock<IRepository<Booking>>();
            var service = new Mock<IBookingService>();
            service.Setup(s => s.BookTicketsAsync(It.IsAny<CurrentUser>(), It.IsAny<int>(), It.IsAny<int>()))
                   .ReturnsAsync(Ticket(7, "sam"));
            var controller = GetBookingsController(repo, service, userId: "sam");

            await controller.BookTickets(new TicketBookingRequest { EventId = 4, Quantity = 2 });

            // The user id comes from the token, never from the request body.
            service.Verify(s => s.BookTicketsAsync(It.Is<CurrentUser>(u => u.Id == "sam" && !u.IsAdmin), 4, 2), Times.Once);
        }

        [Fact]
        public async Task Mine_AsksTheRepositoryOnlyForTheCallersBookings()
        {
            // Capture the QueryOptions the controller builds (Moq Callback), then test its filter.
            QueryOptions<Booking>? captured = null;
            var repo = new Mock<IRepository<Booking>>();
            repo.Setup(r => r.ListAsync(It.IsAny<QueryOptions<Booking>>()))
                .Callback<QueryOptions<Booking>>(options => captured = options)
                .ReturnsAsync(new List<Booking> { Ticket(1, "sam") });
            var controller = GetBookingsController(repo, new Mock<IBookingService>(), userId: "sam");

            var result = await controller.Mine();

            Assert.Single(result);
            var filter = captured!.Where!.Compile();
            Assert.True(filter(Ticket(1, "sam")));
            Assert.False(filter(Ticket(2, "jordan")));
        }

        [Fact]
        public async Task Get_SomeoneElsesBooking_ReturnsNotFound()
        {
            var repo = new Mock<IRepository<Booking>>();
            repo.Setup(r => r.GetAsync(It.IsAny<QueryOptions<Booking>>())).ReturnsAsync(Ticket(9, "jordan"));
            var controller = GetBookingsController(repo, new Mock<IBookingService>(), userId: "sam");

            var result = await controller.Get(9);

            Assert.IsType<NotFoundResult>(result.Result);
        }

        // ---------------------------------------------------------------- AdminController

        private AdminController GetAdminController(Mock<IRepository<Event>> events, Mock<IRepository<Hall>> halls,
            Mock<IRepository<Booking>> bookings, Mock<IBookingService> service)
        {
            var controller = new AdminController(events.Object, halls.Object, bookings.Object, service.Object,
                clock, NullLogger<AdminController>.Instance);
            SignIn(controller, User("admin", Roles.Admin));
            return controller;
        }

        [Fact]
        public async Task DeleteHall_WhenHallDoesNotExist_ReturnsNotFound()
        {
            var halls = new Mock<IRepository<Hall>>();
            halls.Setup(h => h.GetAsync(5)).ReturnsAsync((Hall?)null);
            var controller = GetAdminController(new Mock<IRepository<Event>>(), halls,
                new Mock<IRepository<Booking>>(), new Mock<IBookingService>());

            var result = await controller.DeleteHall(5);

            Assert.IsType<NotFoundResult>(result);
            halls.Verify(h => h.Delete(It.IsAny<Hall>()), Times.Never);
        }

        [Fact]
        public async Task DeleteHall_WithBookings_ThrowsConflict_AndDeletesNothing()
        {
            var halls = new Mock<IRepository<Hall>>();
            halls.Setup(h => h.GetAsync(5)).ReturnsAsync(new Hall { Id = 5, Name = "Gym A" });
            var events = new Mock<IRepository<Event>>();
            events.Setup(e => e.AnyAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Event, bool>>>())).ReturnsAsync(false);
            var bookings = new Mock<IRepository<Booking>>();
            bookings.Setup(b => b.AnyAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Booking, bool>>>())).ReturnsAsync(true);
            var controller = GetAdminController(events, halls, bookings, new Mock<IBookingService>());

            var ex = await Assert.ThrowsAsync<BookingException>(() => controller.DeleteHall(5));

            Assert.Equal(BookingError.Conflict, ex.Error);
            halls.Verify(h => h.Delete(It.IsAny<Hall>()), Times.Never);
            halls.Verify(h => h.SaveAsync(), Times.Never);
        }

        [Fact]
        public async Task Approve_CallsTheServiceOnce_WithTheAdminsNote()
        {
            var service = new Mock<IBookingService>();
            service.Setup(s => s.ApproveRentalAsync(3, It.IsAny<CurrentUser>(), "Enjoy"))
                   .ReturnsAsync(new Booking { Id = 3, Type = BookingType.HallRental, Status = BookingStatus.Approved, Hall = new Hall { Name = "Studio" } });
            var controller = GetAdminController(new Mock<IRepository<Event>>(), new Mock<IRepository<Hall>>(),
                new Mock<IRepository<Booking>>(), service);

            var dto = await controller.Approve(3, new ReviewRequest { Note = "Enjoy" });

            Assert.Equal(BookingStatus.Approved, dto.Status);
            service.Verify(s => s.ApproveRentalAsync(3, It.Is<CurrentUser>(u => u.IsAdmin), "Enjoy"), Times.Once);
        }
    }
}
