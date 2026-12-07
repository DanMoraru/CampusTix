using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using CampusTix.Tests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CampusTix.Tests;

/// <summary>
/// Runs only when SQL Server is reachable (LocalDB by default, or the connection string in
/// CAMPUSTIX_TEST_SQL). Skipped otherwise, so the suite still passes on machines without it.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public static readonly string Server =
        Environment.GetEnvironmentVariable("CAMPUSTIX_TEST_SQL")
        ?? @"Server=(localdb)\mssqllocaldb;Integrated Security=true;TrustServerCertificate=True";

    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            using var c = new SqlConnection(Server + ";Connect Timeout=5");
            c.Open();
            return true;
        }
        catch
        {
            return false;
        }
    });

    public SqlServerFactAttribute()
    {
        if (!Available.Value) Skip = "SQL Server not available (set CAMPUSTIX_TEST_SQL to run this test).";
    }
}

/// <summary>
/// The race-condition tests: many requests hit the same event / hall at the same moment.
/// Without the UPDLOCK + HOLDLOCK serializable transaction these oversell or double-book.
/// </summary>
public class ConcurrencyTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 9, 0, 0);

    private static async Task<(DbContextOptions<AppDbContext> options, int hallId, int eventId)> CreateDatabaseAsync(int capacity)
    {
        var name = "CampusTixTest_" + Guid.NewGuid().ToString("N")[..12];
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer($"{SqlServerFactAttribute.Server};Database={name}", sql => sql.EnableRetryOnFailure(10))
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync(); // the real migration, real SQL Server
        var hall = new Hall { Name = "Race Hall", Location = "X", Capacity = 100, HourlyRate = 10 };
        var ev = new Event
        {
            Title = "Race Event", Category = new Category { Name = "Concerts" }, Hall = hall, Capacity = capacity,
            StartsAt = new DateTime(2026, 12, 20, 19, 0, 0), EndsAt = new DateTime(2026, 12, 20, 21, 0, 0),
        };
        db.AddRange(hall, ev);
        await db.SaveChangesAsync();
        return (options, hall.Id, ev.Id);
    }

    private static async Task DropAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = new AppDbContext(options);
        await db.Database.EnsureDeletedAsync();
    }

    [SqlServerFact]
    public async Task TwentyParallelBuyers_ForFiveSeats_ExactlyFiveSucceed()
    {
        var (options, _, eventId) = await CreateDatabaseAsync(capacity: 5);
        try
        {
            var attempts = Enumerable.Range(0, 20).Select(i => Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                var svc = new BookingService(db, new FakeClock(Now), NullLogger<BookingService>.Instance);
                try
                {
                    await svc.BookTicketsAsync(new CurrentUser($"u{i}", $"u{i}@test.local", $"User {i}", false), eventId, 1);
                    return true;
                }
                catch (BookingException e) when (e.Error == BookingError.Conflict)
                {
                    return false;
                }
            }));

            var results = await Task.WhenAll(attempts);

            Assert.Equal(5, results.Count(ok => ok));
            await using var check = new AppDbContext(options);
            Assert.Equal(5, await new BookingService(check, new FakeClock(Now), NullLogger<BookingService>.Instance).TicketsSoldAsync(eventId));
        }
        finally
        {
            await DropAsync(options);
        }
    }

    [SqlServerFact]
    public async Task TenAdminsApprovingOverlappingRequests_AtTheSameTime_OnlyOneIsApproved()
    {
        var (options, hallId, _) = await CreateDatabaseAsync(capacity: 10);
        try
        {
            int[] ids;
            await using (var db = new AppDbContext(options))
            {
                var requests = Enumerable.Range(0, 10).Select(i => new Booking
                {
                    Type = BookingType.HallRental, Status = BookingStatus.Pending, HallId = hallId,
                    UserId = $"u{i}", UserEmail = $"u{i}@test.local", UserName = $"User {i}", Purpose = "Race",
                    // All overlap 11:00–12:00 on Dec 15.
                    Start = new DateTime(2026, 12, 15, 10, 0, 0).AddMinutes(i * 6),
                    End = new DateTime(2026, 12, 15, 12, 0, 0).AddMinutes(i * 6),
                    CreatedAt = Now,
                }).ToList();
                db.Bookings.AddRange(requests);
                await db.SaveChangesAsync();
                ids = requests.Select(r => r.Id).ToArray();
            }

            var admin = new CurrentUser("admin", "admin@test.local", "Admin", true);
            var attempts = ids.Select(id => Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                try
                {
                    await new BookingService(db, new FakeClock(Now), NullLogger<BookingService>.Instance).ApproveRentalAsync(id, admin, null);
                    return true;
                }
                catch (BookingException e) when (e.Error == BookingError.Conflict)
                {
                    return false;
                }
            }));

            var results = await Task.WhenAll(attempts);

            Assert.Equal(1, results.Count(ok => ok));
            await using var check = new AppDbContext(options);
            Assert.Equal(1, await check.Bookings.CountAsync(b => b.Status == BookingStatus.Approved));
        }
        finally
        {
            await DropAsync(options);
        }
    }
}
