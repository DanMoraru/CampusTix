using CampusTix.Api.Data;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CampusTix.Tests;

/// <summary>Business rules and conflict detection in <see cref="BookingService"/>.</summary>
public class BookingServiceTests : IDisposable
{
    private readonly SqliteTestDb _db = new();
    private readonly FakeClock _clock = new(TestData.Now);
    private readonly TestData.World _w;

    public BookingServiceTests()
    {
        using var db = _db.NewContext();
        _w = TestData.Seed(db);
    }

    public void Dispose() => _db.Dispose();

    private (BookingService svc, AppDbContext db) Service()
    {
        var db = _db.NewContext();
        return (new BookingService(db, _clock, NullLogger<BookingService>.Instance), db);
    }

    private static DateTime Dec(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0);

    private static HallRentalRequest Rental(int hallId, DateTime start, DateTime end) =>
        new() { HallId = hallId, Start = start, End = end, Purpose = "Club meeting" };

    private void Add(params object[] entities)
    {
        using var db = _db.NewContext();
        db.AddRange(entities);
        db.SaveChanges();
    }

    // ------------------------------------------------------------------ tickets

    [Fact]
    public async Task BookTickets_WithSeatsAvailable_IsApprovedImmediately()
    {
        var (svc, _) = Service();

        var b = await svc.BookTicketsAsync(TestData.Sam, _w.EventId, 3);

        Assert.Equal(BookingStatus.Approved, b.Status);
        Assert.Equal(15m, b.TotalPrice);
        Assert.Equal(Dec(10, 19), b.Start); // ticket carries the event's time
    }

    [Fact]
    public async Task BookTickets_MoreThanSeatsLeft_IsRejectedWithConflict()
    {
        var (svc, _) = Service();
        await svc.BookTicketsAsync(TestData.Jordan, _w.EventId, 8);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 3));

        Assert.Equal(BookingError.Conflict, ex.Error);
        Assert.Contains("Only 2", ex.Message);
    }

    [Fact]
    public async Task BookTickets_FillingCapacityExactly_ThenEventIsSoldOut()
    {
        await Service().svc.BookTicketsAsync(TestData.Jordan, _w.EventId, 10);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 1));

        Assert.Equal(BookingError.Conflict, ex.Error);
        Assert.Contains("sold out", ex.Message);
    }

    [Fact]
    public async Task CancelledTickets_FreeTheirSeats()
    {
        var full = await Service().svc.BookTicketsAsync(TestData.Jordan, _w.EventId, 10);
        await Service().svc.CancelAsync(TestData.Jordan, full.Id);

        var b = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 10);

        Assert.Equal(BookingStatus.Approved, b.Status);
        Assert.Equal(10, await Service().svc.TicketsSoldAsync(_w.EventId));
    }

    [Fact]
    public async Task BookTickets_AfterEventStarted_IsInvalid()
    {
        _clock.Now = Dec(10, 19, 30);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 1));

        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(BookingRules.MaxTicketsPerBooking + 1)]
    public async Task BookTickets_QuantityOutOfRange_IsInvalid(int quantity)
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, quantity));
        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Fact]
    public async Task BookTickets_UnknownEvent_IsNotFound()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.BookTicketsAsync(TestData.Sam, 9999, 1));
        Assert.Equal(BookingError.NotFound, ex.Error);
    }

    // ------------------------------------------------------------------ hall rentals

    [Fact]
    public async Task RequestHall_FreeSlot_IsPendingAndPriced()
    {
        var b = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 10), Dec(5, 13)));

        Assert.Equal(BookingStatus.Pending, b.Status);
        Assert.Equal(60m, b.TotalPrice); // 3 h × $20
    }

    [Fact]
    public async Task RequestHall_OverlappingApprovedRental_IsRejectedWithConflict()
    {
        Add(TestData.ApprovedRental(_w.HallId, Dec(5, 10), Dec(5, 12)));

        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 11), Dec(5, 13))));

        Assert.Equal(BookingError.Conflict, ex.Error);
        Assert.Contains("approved rental", ex.Message);
    }

    [Fact]
    public async Task RequestHall_SlotInsideAnExistingRental_IsRejected()
    {
        Add(TestData.ApprovedRental(_w.HallId, Dec(5, 9), Dec(5, 17)));

        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 12), Dec(5, 13))));

        Assert.Equal(BookingError.Conflict, ex.Error);
    }

    [Theory]
    [InlineData(8, 10)]  // ends exactly when the existing rental starts
    [InlineData(12, 14)] // starts exactly when the existing rental ends
    public async Task RequestHall_BackToBackWithExistingRental_IsAllowed(int fromHour, int toHour)
    {
        Add(TestData.ApprovedRental(_w.HallId, Dec(5, 10), Dec(5, 12)));

        var b = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, fromHour), Dec(5, toHour)));

        Assert.Equal(BookingStatus.Pending, b.Status);
    }

    [Fact]
    public async Task RequestHall_SameTimeInADifferentHall_IsAllowed()
    {
        Add(TestData.ApprovedRental(_w.HallId, Dec(5, 10), Dec(5, 12)));

        var b = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.OtherHallId, Dec(5, 10), Dec(5, 12)));

        Assert.Equal(BookingStatus.Pending, b.Status);
    }

    [Fact]
    public async Task RequestHall_OverlappingAnEventInThatHall_IsRejectedWithConflict()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(10, 18), Dec(10, 20))));

        Assert.Equal(BookingError.Conflict, ex.Error);
        Assert.Contains("Concert", ex.Message);
    }

    [Fact]
    public async Task RequestHall_OverlappingOnlyAPendingRequest_IsAllowed()
    {
        await Service().svc.RequestHallAsync(TestData.Jordan, Rental(_w.HallId, Dec(5, 10), Dec(5, 12)));

        var b = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 11), Dec(5, 13)));

        Assert.Equal(BookingStatus.Pending, b.Status); // the admin decides which one wins
    }

    [Fact]
    public async Task RequestHall_EndBeforeStart_IsInvalid()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 12), Dec(5, 10))));
        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Fact]
    public async Task RequestHall_InThePast_IsInvalid()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(1, 7), Dec(1, 8))));
        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Fact]
    public async Task RequestHall_LongerThanMaximum_IsInvalid()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 6), Dec(5, 20))));
        Assert.Equal(BookingError.Validation, ex.Error);
    }

    // ------------------------------------------------------------------ admin review

    [Fact]
    public async Task ApproveRental_WhenAnOverlappingRequestWasApprovedFirst_IsRejectedWithConflict()
    {
        var first = await Service().svc.RequestHallAsync(TestData.Jordan, Rental(_w.HallId, Dec(5, 10), Dec(5, 12)));
        var second = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 11), Dec(5, 13)));

        var approved = await Service().svc.ApproveRentalAsync(first.Id, TestData.Admin, "ok");
        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.ApproveRentalAsync(second.Id, TestData.Admin, null));

        Assert.Equal(BookingStatus.Approved, approved.Status);
        Assert.Equal("admin@test.local", approved.ReviewedBy);
        Assert.Equal(BookingError.Conflict, ex.Error);
    }

    [Fact]
    public async Task RejectRental_StoresStatusAndNote_AndCannotBeReviewedTwice()
    {
        var req = await Service().svc.RequestHallAsync(TestData.Sam, Rental(_w.HallId, Dec(5, 10), Dec(5, 12)));

        var rejected = await Service().svc.RejectRentalAsync(req.Id, TestData.Admin, "Hall under maintenance");
        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.ApproveRentalAsync(req.Id, TestData.Admin, null));

        Assert.Equal(BookingStatus.Rejected, rejected.Status);
        Assert.Equal("Hall under maintenance", rejected.AdminNote);
        Assert.Equal(BookingError.Conflict, ex.Error);
    }

    [Fact]
    public async Task ApproveRental_OnATicket_IsInvalid()
    {
        var ticket = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 1);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.ApproveRentalAsync(ticket.Id, TestData.Admin, null));

        Assert.Equal(BookingError.Validation, ex.Error);
    }

    // ------------------------------------------------------------------ cancellation (48h rule)

    [Fact]
    public async Task Cancel_WithMoreThan48HoursNotice_Succeeds()
    {
        var b = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 2);
        _clock.Now = Dec(8, 18, 59); // 48h 01m before the concert

        var cancelled = await Service().svc.CancelAsync(TestData.Sam, b.Id);

        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public async Task Cancel_WithLessThan48HoursNotice_IsInvalid()
    {
        var b = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 2);
        _clock.Now = Dec(8, 19, 1); // 47h 59m before the concert

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.CancelAsync(TestData.Sam, b.Id));

        Assert.Equal(BookingError.Validation, ex.Error);
        Assert.Contains("48 hours", ex.Message);
    }

    [Fact]
    public async Task Cancel_SomeoneElsesBooking_LooksLikeNotFound()
    {
        var b = await Service().svc.BookTicketsAsync(TestData.Jordan, _w.EventId, 1);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.CancelAsync(TestData.Sam, b.Id));

        Assert.Equal(BookingError.NotFound, ex.Error);
    }

    [Fact]
    public async Task Cancel_Twice_IsInvalid()
    {
        var b = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 1);
        await Service().svc.CancelAsync(TestData.Sam, b.Id);

        var ex = await Assert.ThrowsAsync<BookingException>(() => Service().svc.CancelAsync(TestData.Sam, b.Id));

        Assert.Equal(BookingError.Validation, ex.Error);
    }

    // ------------------------------------------------------------------ admin event scheduling

    private EventUpsertDto NewEvent(int hallId, DateTime start, DateTime end, int capacity = 20) => new()
    {
        Title = "Workshop", CategoryId = _w.CategoryId, HallId = hallId,
        StartsAt = start, EndsAt = end, Capacity = capacity, Price = 0, IsActive = true,
    };

    [Fact]
    public async Task CreateEvent_OverlappingAnApprovedRental_IsRejectedWithConflict()
    {
        Add(TestData.ApprovedRental(_w.HallId, Dec(6, 14), Dec(6, 16)));

        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.SaveEventAsync(null, NewEvent(_w.HallId, Dec(6, 15), Dec(6, 17))));

        Assert.Equal(BookingError.Conflict, ex.Error);
    }

    [Fact]
    public async Task CreateEvent_OverlappingAnotherEvent_IsRejectedWithConflict()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.SaveEventAsync(null, NewEvent(_w.HallId, Dec(10, 20), Dec(10, 22))));

        Assert.Equal(BookingError.Conflict, ex.Error);
    }

    [Fact]
    public async Task CreateEvent_BiggerThanTheHall_IsInvalid()
    {
        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.SaveEventAsync(null, NewEvent(_w.OtherHallId, Dec(6, 15), Dec(6, 17), capacity: 31)));

        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Fact]
    public async Task UpdateEvent_CapacityBelowTicketsSold_IsInvalid()
    {
        await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 6);

        var ex = await Assert.ThrowsAsync<BookingException>(() =>
            Service().svc.SaveEventAsync(_w.EventId, NewEvent(_w.HallId, Dec(10, 19), Dec(10, 21), capacity: 5)));

        Assert.Equal(BookingError.Validation, ex.Error);
    }

    [Fact]
    public async Task UpdateEvent_NewTimes_AreCopiedToExistingTickets()
    {
        var ticket = await Service().svc.BookTicketsAsync(TestData.Sam, _w.EventId, 1);

        // Moving the event onto itself (same hall, overlapping its old slot) must not conflict with itself.
        await Service().svc.SaveEventAsync(_w.EventId, NewEvent(_w.HallId, Dec(10, 20), Dec(10, 22), capacity: 10));

        using var db = _db.NewContext();
        var reloaded = await db.Bookings.SingleAsync(b => b.Id == ticket.Id);
        Assert.Equal(Dec(10, 20), reloaded.Start);
        Assert.Equal(Dec(10, 22), reloaded.End);
    }
}
