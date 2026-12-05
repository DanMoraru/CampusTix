using System.Data;
using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace CampusTix.Api.Services;

/// <summary>The signed-in caller, read from the JWT.</summary>
public record CurrentUser(string Id, string Email, string Name, bool IsAdmin);

/// <summary>Booking rules and conflict detection (implemented by <see cref="BookingService"/>).</summary>
public interface IBookingService
{
    Task<Booking> BookTicketsAsync(CurrentUser user, int eventId, int quantity);
    Task<Booking> RequestHallAsync(CurrentUser user, HallRentalRequest request);
    Task<Booking> CancelAsync(CurrentUser user, int bookingId);
    Task<Booking> ApproveRentalAsync(int bookingId, CurrentUser admin, string? note);
    Task<Booking> RejectRentalAsync(int bookingId, CurrentUser admin, string? note);
    Task<Event> SaveEventAsync(int? id, EventUpsertDto dto);
    Task<string?> FindHallConflictAsync(int hallId, DateTime start, DateTime end, int? ignoreEventId = null, int? ignoreBookingId = null);
    Task<int> TicketsSoldAsync(int eventId);
}

/// <summary>
/// All booking rules and CONFLICT DETECTION live here, in one place, inside the API.
///
/// Two kinds of conflict are prevented:
///   1. Halls: no two things may occupy a hall at the same time. "Things" are active events
///      held in the hall and approved rentals. Two slots overlap when
///      newStart &lt; existingEnd AND newEnd &gt; existingStart (touching end-to-start is fine).
///   2. Events: approved tickets may never exceed the event's capacity.
///
/// Race conditions: every write runs in a SERIALIZABLE transaction that first locks the
/// parent row (the hall or the event) with UPDLOCK, HOLDLOCK. Two simultaneous requests for
/// the same hall/event therefore queue up: the second one waits, re-reads the data the first
/// one committed, and gets a 409 Conflict instead of creating a double booking.
/// </summary>
public class BookingService(AppDbContext db, IClock clock, ILogger<BookingService> log) : IBookingService
{
    // ------------------------------------------------------------------ member actions

    public Task<Booking> BookTicketsAsync(CurrentUser user, int eventId, int quantity) =>
        InSerializableTransactionAsync("BookTickets", user.Id, async () =>
        {
            if (quantity < 1 || quantity > BookingRules.MaxTicketsPerBooking)
                throw BookingException.Invalid($"You can book between 1 and {BookingRules.MaxTicketsPerBooking} tickets at a time.");

            await LockEventRowAsync(eventId);

            var ev = await db.Events.Include(e => e.Hall).FirstOrDefaultAsync(e => e.Id == eventId)
                     ?? throw BookingException.NotFound("Event");
            if (!ev.IsActive)
                throw BookingException.Invalid("This event is not open for booking.");
            if (ev.StartsAt <= clock.Now)
                throw BookingException.Invalid("This event has already started.");

            var left = ev.Capacity - await TicketsSoldAsync(ev.Id);
            if (quantity > left)
                throw BookingException.Conflict(left <= 0
                    ? $"\"{ev.Title}\" is sold out."
                    : $"Only {left} ticket(s) left for \"{ev.Title}\".");

            var booking = new Booking
            {
                Type = BookingType.Ticket,
                Status = BookingStatus.Approved, // tickets are confirmed instantly
                UserId = user.Id,
                UserEmail = user.Email,
                UserName = user.Name,
                EventId = ev.Id,
                Event = ev,
                Start = ev.StartsAt,
                End = ev.EndsAt,
                Quantity = quantity,
                TotalPrice = ev.Price * quantity,
                CreatedAt = clock.Now,
            };
            db.Bookings.Add(booking);
            return booking;
        });

    public Task<Booking> RequestHallAsync(CurrentUser user, HallRentalRequest request) =>
        InSerializableTransactionAsync("RequestHall", user.Id, async () =>
        {
            ValidateSlot(request.Start, request.End);
            if (request.End - request.Start > BookingRules.MaxRentalLength)
                throw BookingException.Invalid($"A rental can last at most {BookingRules.MaxRentalLength.TotalHours:0} hours.");
            if (string.IsNullOrWhiteSpace(request.Purpose))
                throw BookingException.Invalid("Tell us what the hall is for.");

            await LockHallRowAsync(request.HallId);

            var hall = await db.Halls.FirstOrDefaultAsync(h => h.Id == request.HallId)
                       ?? throw BookingException.NotFound("Hall");
            if (!hall.IsActive)
                throw BookingException.Invalid($"{hall.Name} is not available for rental.");

            var conflict = await FindHallConflictAsync(hall.Id, request.Start, request.End);
            if (conflict is not null)
                throw BookingException.Conflict($"{hall.Name} is already taken: {conflict}.");

            var duplicate = await db.Bookings.AnyAsync(b =>
                b.Type == BookingType.HallRental && b.HallId == hall.Id && b.UserId == user.Id &&
                b.Status == BookingStatus.Pending &&
                b.Start < request.End && request.Start < b.End);
            if (duplicate)
                throw BookingException.Conflict("You already have a pending request for this hall at that time.");

            var booking = new Booking
            {
                Type = BookingType.HallRental,
                Status = BookingStatus.Pending, // an admin must approve it
                UserId = user.Id,
                UserEmail = user.Email,
                UserName = user.Name,
                HallId = hall.Id,
                Hall = hall,
                Start = request.Start,
                End = request.End,
                Quantity = 1,
                TotalPrice = Math.Round(hall.HourlyRate * (decimal)(request.End - request.Start).TotalHours, 2),
                Purpose = request.Purpose.Trim(),
                CreatedAt = clock.Now,
            };
            db.Bookings.Add(booking);
            return booking;
        });

    public Task<Booking> CancelAsync(CurrentUser user, int bookingId) =>
        InSerializableTransactionAsync("CancelBooking", user.Id, async () =>
        {
            var booking = await db.Bookings.WithDetails().FirstOrDefaultAsync(b => b.Id == bookingId);
            // Someone else's booking looks exactly like a missing one (no information leak).
            if (booking is null || booking.UserId != user.Id)
                throw BookingException.NotFound("Booking");

            if (booking.Status is not (BookingStatus.Pending or BookingStatus.Approved))
                throw BookingException.Invalid($"This booking is already {booking.Status.ToString().ToLowerInvariant()}.");
            if (booking.Start - clock.Now < BookingRules.CancellationNotice)
                throw BookingException.Invalid($"Bookings can only be cancelled at least {BookingRules.CancellationNotice.TotalHours:0} hours before they start.");

            booking.Status = BookingStatus.Cancelled;
            return booking;
        });

    // ------------------------------------------------------------------ admin actions

    public Task<Booking> ApproveRentalAsync(int bookingId, CurrentUser admin, string? note) =>
        InSerializableTransactionAsync("ApproveRental", admin.Id, async () =>
        {
            var hallId = await db.Bookings.Where(b => b.Id == bookingId).Select(b => b.HallId).FirstOrDefaultAsync();
            if (hallId is not null) await LockHallRowAsync(hallId.Value);

            var booking = await LoadPendingRentalAsync(bookingId);
            if (booking.Start <= clock.Now)
                throw BookingException.Invalid("This request is for a time that has already passed.");

            // Re-check at approval time: another request for the same slot may have been
            // approved, or an event scheduled, since this one was submitted.
            var conflict = await FindHallConflictAsync(booking.HallId!.Value, booking.Start, booking.End, ignoreBookingId: booking.Id);
            if (conflict is not null)
                throw BookingException.Conflict($"Cannot approve: {booking.Hall!.Name} is already taken: {conflict}.");

            booking.Status = BookingStatus.Approved;
            booking.ReviewedAt = clock.Now;
            booking.ReviewedBy = admin.Email;
            booking.AdminNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            return booking;
        });

    public Task<Booking> RejectRentalAsync(int bookingId, CurrentUser admin, string? note) =>
        InSerializableTransactionAsync("RejectRental", admin.Id, async () =>
        {
            var booking = await LoadPendingRentalAsync(bookingId);
            booking.Status = BookingStatus.Rejected;
            booking.ReviewedAt = clock.Now;
            booking.ReviewedBy = admin.Email;
            booking.AdminNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            return booking;
        });

    /// <summary>Create (id = null) or update an event. Events occupy their hall, so the same conflict rules apply.</summary>
    public Task<Event> SaveEventAsync(int? id, EventUpsertDto dto) =>
        InSerializableTransactionAsync(id is null ? "CreateEvent" : "UpdateEvent", null, async () =>
        {
            if (dto.EndsAt <= dto.StartsAt)
                throw BookingException.Invalid("The event must end after it starts.");

            await LockHallRowAsync(dto.HallId);

            var hall = await db.Halls.FirstOrDefaultAsync(h => h.Id == dto.HallId) ?? throw BookingException.NotFound("Venue");
            if (!await db.Categories.AnyAsync(c => c.Id == dto.CategoryId)) throw BookingException.NotFound("Category");
            if (dto.Capacity > hall.Capacity)
                throw BookingException.Invalid($"{hall.Name} only holds {hall.Capacity} people.");

            Event ev;
            if (id is null)
            {
                if (dto.StartsAt <= clock.Now) throw BookingException.Invalid("New events must start in the future.");
                if (!hall.IsActive) throw BookingException.Invalid($"{hall.Name} is not active.");
                ev = new Event();
                db.Events.Add(ev);
            }
            else
            {
                await LockEventRowAsync(id.Value);
                ev = await db.Events.FirstOrDefaultAsync(e => e.Id == id) ?? throw BookingException.NotFound("Event");
                var sold = await TicketsSoldAsync(ev.Id);
                if (dto.Capacity < sold)
                    throw BookingException.Invalid($"{sold} tickets are already sold; capacity cannot go below that.");
            }

            if (dto.IsActive)
            {
                var conflict = await FindHallConflictAsync(hall.Id, dto.StartsAt, dto.EndsAt, ignoreEventId: id);
                if (conflict is not null)
                    throw BookingException.Conflict($"{hall.Name} is already taken: {conflict}.");
            }

            var timesChanged = ev.StartsAt != dto.StartsAt || ev.EndsAt != dto.EndsAt;
            ev.Title = dto.Title.Trim();
            ev.Description = dto.Description?.Trim() ?? "";
            ev.CategoryId = dto.CategoryId;
            ev.HallId = hall.Id;
            ev.StartsAt = dto.StartsAt;
            ev.EndsAt = dto.EndsAt;
            ev.Capacity = dto.Capacity;
            ev.Price = dto.Price;
            ev.IsActive = dto.IsActive;

            // Tickets carry a copy of the event's times (for "my bookings" and the 48h rule).
            if (id is not null && timesChanged)
            {
                foreach (var t in await db.Bookings.Where(b => b.EventId == ev.Id).ToListAsync())
                {
                    t.Start = dto.StartsAt;
                    t.End = dto.EndsAt;
                }
            }
            return ev;
        });

    // ------------------------------------------------------------------ conflict detection

    /// <summary>
    /// Returns a human-readable description of whatever already occupies the hall during
    /// [start, end), or null when the slot is free. Pending/rejected/cancelled rentals and
    /// inactive events do not block a hall.
    /// </summary>
    public async Task<string?> FindHallConflictAsync(int hallId, DateTime start, DateTime end,
        int? ignoreEventId = null, int? ignoreBookingId = null)
    {
        var ev = await db.Events
            .Where(e => e.HallId == hallId && e.IsActive
                        && (ignoreEventId == null || e.Id != ignoreEventId)
                        && e.StartsAt < end && start < e.EndsAt)
            .OrderBy(e => e.StartsAt)
            .Select(e => new { e.Title, e.StartsAt, e.EndsAt })
            .FirstOrDefaultAsync();
        if (ev is not null)
            return $"\"{ev.Title}\" runs {ev.StartsAt:MMM d, HH:mm}–{ev.EndsAt:HH:mm}";

        var rental = await db.Bookings
            .Where(b => b.Type == BookingType.HallRental && b.HallId == hallId
                        && b.Status == BookingStatus.Approved
                        && (ignoreBookingId == null || b.Id != ignoreBookingId)
                        && b.Start < end && start < b.End)
            .OrderBy(b => b.Start)
            .Select(b => new { b.Start, b.End })
            .FirstOrDefaultAsync();
        if (rental is not null)
            return $"an approved rental runs {rental.Start:MMM d, HH:mm}–{rental.End:HH:mm}";

        return null;
    }

    public async Task<int> TicketsSoldAsync(int eventId) =>
        await db.Bookings
            .Where(b => b.EventId == eventId && b.Type == BookingType.Ticket && b.Status == BookingStatus.Approved)
            .SumAsync(b => (int?)b.Quantity) ?? 0;

    // ------------------------------------------------------------------ helpers

    private void ValidateSlot(DateTime start, DateTime end)
    {
        if (end <= start) throw BookingException.Invalid("The end time must be after the start time.");
        if (start <= clock.Now) throw BookingException.Invalid("You can only book times in the future.");
    }

    private async Task<Booking> LoadPendingRentalAsync(int bookingId)
    {
        var booking = await db.Bookings.WithDetails().FirstOrDefaultAsync(b => b.Id == bookingId)
                      ?? throw BookingException.NotFound("Booking");
        if (booking.Type != BookingType.HallRental)
            throw BookingException.Invalid("Only hall rentals need approval; tickets are confirmed instantly.");
        if (booking.Status != BookingStatus.Pending)
            throw BookingException.Conflict($"This request was already {booking.Status.ToString().ToLowerInvariant()}.");
        return booking;
    }

    // UPDLOCK + HOLDLOCK on the parent row = "I intend to write here; everyone else wait".
    // Only SQL Server understands these hints; the SQLite test database serializes writers anyway.
    private Task LockHallRowAsync(int hallId) =>
        db.Database.IsSqlServer()
            ? db.Database.ExecuteSqlRawAsync("SELECT Id FROM [Halls] WITH (UPDLOCK, HOLDLOCK) WHERE Id = {0}", hallId)
            : Task.CompletedTask;

    private Task LockEventRowAsync(int eventId) =>
        db.Database.IsSqlServer()
            ? db.Database.ExecuteSqlRawAsync("SELECT Id FROM [Events] WITH (UPDLOCK, HOLDLOCK) WHERE Id = {0}", eventId)
            : Task.CompletedTask;

    /// <summary>
    /// Runs <paramref name="work"/> in a SERIALIZABLE transaction and saves. Wrapped in the
    /// EF execution strategy so transient Azure SQL errors (and deadlock victims) are retried.
    /// Every outcome is logged with structured fields (visible in Application Insights).
    /// </summary>
    private async Task<T> InSerializableTransactionAsync<T>(string operation, string? actorId, Func<Task<T>> work)
    {
        T result;
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            result = await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must start from a clean slate
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var r = await work();
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return r;
            });
        }
        catch (BookingException ex)
        {
            // Conflicts are the interesting ones: "someone tried to double-book".
            log.LogWarning("{Operation} refused for {ActorId}: {BookingError} - {Reason}", operation, actorId, ex.Error, ex.Message);
            throw;
        }

        switch (result)
        {
            case Booking b:
                log.LogInformation(
                    "{Operation} succeeded: booking {BookingId} ({BookingType}, {BookingStatus}) for {UserId}, event {EventId}, hall {HallId}, qty {Quantity}, by {ActorId}",
                    operation, b.Id, b.Type, b.Status, b.UserId, b.EventId, b.HallId, b.Quantity, actorId);
                break;
            case Event e:
                log.LogInformation("{Operation} succeeded: event {EventId} \"{Title}\" in hall {HallId}, {StartsAt}–{EndsAt}",
                    operation, e.Id, e.Title, e.HallId, e.StartsAt, e.EndsAt);
                break;
        }
        return result;
    }
}

public static class BookingQueryExtensions
{
    public static IQueryable<Booking> WithDetails(this IQueryable<Booking> q) =>
        q.Include(b => b.Event).ThenInclude(e => e!.Hall).Include(b => b.Hall);
}
