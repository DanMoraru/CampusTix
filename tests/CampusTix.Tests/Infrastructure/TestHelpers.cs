using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using CampusTix.Shared;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CampusTix.Tests.Infrastructure;

public sealed class FakeClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}

/// <summary>
/// A real relational database (SQLite in memory) so foreign keys, check constraints and
/// transactions behave like they do on SQL Server. Each test class gets a fresh one.
/// </summary>
public sealed class SqliteTestDb : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteTestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}

/// <summary>A small, fully controlled world: one category, two halls, one event.</summary>
public static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 1, 9, 0, 0);

    public static readonly CurrentUser Sam = new("user-sam", "sam@test.local", "Sam", false);
    public static readonly CurrentUser Jordan = new("user-jordan", "jordan@test.local", "Jordan", false);
    public static readonly CurrentUser Admin = new("user-admin", "admin@test.local", "Admin", true);

    public record World(int CategoryId, int HallId, int OtherHallId, int EventId);

    /// <summary>
    /// Hall "Studio" (cap 50) hosts "Concert" on Dec 10, 19:00–21:00 with 10 seats.
    /// Hall "Annex" is empty.
    /// </summary>
    public static World Seed(AppDbContext db)
    {
        var cat = new Category { Name = "Concerts" };
        var studio = new Hall { Name = "Studio", Location = "B-1", Capacity = 50, HourlyRate = 20m };
        var annex = new Hall { Name = "Annex", Location = "B-2", Capacity = 30, HourlyRate = 10m };
        var ev = new Event
        {
            Title = "Concert", Category = cat, Hall = studio, Capacity = 10, Price = 5m,
            StartsAt = new DateTime(2026, 12, 10, 19, 0, 0), EndsAt = new DateTime(2026, 12, 10, 21, 0, 0),
        };
        db.AddRange(cat, studio, annex, ev);
        db.SaveChanges();
        return new World(cat.Id, studio.Id, annex.Id, ev.Id);
    }

    public static Booking ApprovedRental(int hallId, DateTime start, DateTime end, CurrentUser? who = null)
    {
        who ??= Jordan;
        return new Booking
        {
            Type = BookingType.HallRental, Status = BookingStatus.Approved, HallId = hallId,
            UserId = who.Id, UserEmail = who.Email, UserName = who.Name,
            Start = start, End = end, Purpose = "Existing", CreatedAt = Now,
        };
    }
}
