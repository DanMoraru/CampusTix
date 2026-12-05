using CampusTix.Api.Models;
using CampusTix.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using CampusTix.Api.Services;

namespace CampusTix.Api.Data;

/// <summary>The seeded accounts. Fixed IDs so the seeded bookings can refer to them.</summary>
public static class SeedUsers
{
    public record SeedUser(string Id, string Email, string DisplayName, string Role);

    public static readonly SeedUser[] All =
    [
        new("a1000000-0000-0000-0000-000000000001", "admin@campustix.local", "Alex Admin", Roles.Admin),
        new("a1000000-0000-0000-0000-000000000002", "events@campustix.local", "Morgan Events", Roles.Admin),
        new("b1000000-0000-0000-0000-000000000001", "sam@campustix.local", "Sam Student", Roles.Member),
        new("b1000000-0000-0000-0000-000000000002", "jordan@campustix.local", "Jordan Lee", Roles.Member),
        new("b1000000-0000-0000-0000-000000000003", "priya@campustix.local", "Priya Patel", Roles.Member),
        new("b1000000-0000-0000-0000-000000000004", "lucas@campustix.local", "Lucas Martin", Roles.Member),
        new("b1000000-0000-0000-0000-000000000005", "chloe@campustix.local", "Chloe Tremblay", Roles.Member),
    ];

    public static SeedUser[] Admins => All.Where(u => u.Role == Roles.Admin).ToArray();
    public static SeedUser[] Members => All.Where(u => u.Role == Roles.Member).ToArray();
}

/// <summary>
/// Repeatable seed: roles, 7 users (2 admins, 5 members), 4 categories, 10 halls,
/// 12 events (22 bookable resources) and bookings in every status. Dates are relative to
/// "today" so the demo always shows upcoming events. Each part runs only if its table is empty.
///
/// The demo accounts' password is read from configuration ("Seed:DefaultPassword":
/// user-secrets locally, Key Vault in Azure). Without it, no accounts are created.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var now = services.GetRequiredService<IClock>().Now;

        await SeedIdentityAsync(services, config["Seed:DefaultPassword"], logger);
        await SeedCatalogAsync(db, now);
    }

    private static async Task SeedIdentityAsync(IServiceProvider services, string? password, ILogger logger)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Admin, Roles.Member })
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.Users.AnyAsync()) return;
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Seed:DefaultPassword is not set; demo accounts were not created.");
            return;
        }

        foreach (var seed in SeedUsers.All)
        {
            var user = new ApplicationUser
            {
                Id = seed.Id, UserName = seed.Email, Email = seed.Email, EmailConfirmed = true, DisplayName = seed.DisplayName,
            };
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    $"Could not seed {seed.Email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            await users.AddToRoleAsync(user, seed.Role);
        }
        logger.LogInformation("Seeded {Count} demo accounts", SeedUsers.All.Length);
    }

    private static async Task SeedCatalogAsync(AppDbContext db, DateTime now)
    {
        if (await db.Categories.AnyAsync()) return;

        var concerts = new Category { Name = "Concerts" };
        var sports = new Category { Name = "Sports" };
        var academic = new Category { Name = "Academic" };
        var social = new Category { Name = "Social" };
        db.Categories.AddRange(concerts, sports, academic, social);

        Hall H(string name, string location, int cap, decimal rate, string desc) =>
            new() { Name = name, Location = location, Capacity = cap, HourlyRate = rate, Description = desc };

        var auditorium = H("Main Auditorium", "Building A, ground floor", 400, 120m, "Tiered seating, stage lighting, full sound system.");
        var blackBox = H("Black Box Theatre", "Building C, room C-110", 120, 60m, "Flexible black-box space for performances and rehearsals.");
        var gymA = H("Gym A", "Sports Complex, level 1", 300, 80m, "Full-size court with bleachers.");
        var gymB = H("Gym B", "Sports Complex, level 2", 250, 70m, "Multi-sport court, volleyball nets available.");
        var cafe = H("Café Terrace", "Student Centre, 2nd floor", 80, 40m, "Casual space with a small stage and coffee bar.");
        var lecture = H("Lecture Hall B-201", "Building B, 2nd floor", 150, 50m, "Projector, lecture capture, wheelchair accessible.");
        var music = H("Music Room M-12", "Arts Wing, basement", 40, 25m, "Sound-treated room with piano and PA.");
        var seminar = H("Seminar Room S-3", "Library, 3rd floor", 30, 20m, "Boardroom table, whiteboard wall, video conferencing.");
        var atrium = H("Atrium", "Main entrance hall", 200, 90m, "Open hall for fairs, receptions and exhibitions.");
        var rooftop = H("Rooftop Lounge", "Student Centre, rooftop", 60, 45m, "Lounge seating with a city view.");
        db.Halls.AddRange(auditorium, blackBox, gymA, gymB, cafe, lecture, music, seminar, atrium, rooftop);

        var today = now.Date;
        DateTime At(int days, int hour, int minute = 0) => today.AddDays(days).AddHours(hour).AddMinutes(minute);

        Event E(string title, Category c, Hall h, DateTime start, DateTime end, int cap, decimal price, string desc) =>
            new() { Title = title, Category = c, Hall = h, StartsAt = start, EndsAt = end, Capacity = cap, Price = price, Description = desc };

        var hackathon = E("Hackathon Kickoff", academic, atrium, At(1, 18), At(1, 21), 150, 0m,
            "Form teams, meet the sponsors and hear the challenge for this year's 24-hour hackathon.");
        var basketball = E("Varsity Basketball: Home Opener", sports, gymA, At(3, 18), At(3, 20), 280, 5m,
            "Cheer on the varsity team in the first home game of the season.");
        var openMic = E("Open Mic Night", social, cafe, At(4, 20), At(4, 23), 70, 3m,
            "Music, poetry, comedy — sign up at the door for a 5-minute slot.");
        var jazz = E("Jazz Night", concerts, blackBox, At(5, 19, 30), At(5, 22), 40, 15m,
            "An intimate evening with the college jazz ensemble. Very limited seating.");
        var aiLecture = E("Guest Lecture: AI Ethics", academic, lecture, At(6, 13), At(6, 15), 140, 0m,
            "A guest speaker on bias, privacy and accountability in AI systems.");
        var boardGames = E("Board Game Social", social, rooftop, At(7, 18), At(7, 22), 50, 0m,
            "Bring a friend, we bring the games and the snacks.");
        var careerFair = E("Career Fair", academic, atrium, At(8, 10), At(8, 16), 200, 0m,
            "Meet 40+ employers hiring for internships and full-time roles.");
        var yoga = E("Yoga & Wellness Morning", sports, gymA, At(9, 8), At(9, 9, 30), 60, 0m,
            "Beginner-friendly yoga session before exam season. Mats provided.");
        var orchestra = E("Student Orchestra Winter Concert", concerts, auditorium, At(10, 19), At(10, 21), 380, 10m,
            "The student orchestra performs a winter programme of classical favourites.");
        var volleyball = E("Intramural Volleyball Tournament", sports, gymB, At(12, 9), At(12, 17), 200, 0m,
            "Round-robin tournament, spectators welcome all day.");
        var bands = E("Battle of the Bands", concerts, blackBox, At(15, 19), At(15, 23), 120, 12m,
            "Six student bands, one trophy. Audience vote decides the winner.");
        var gala = E("Winter Gala", social, auditorium, At(18, 19), At(18, 23, 30), 350, 45m,
            "The formal end-of-term celebration: dinner, DJ and dancing.");
        db.Events.AddRange(hackathon, basketball, openMic, jazz, aiLecture, boardGames, careerFair, yoga, orchestra, volleyball, bands, gala);

        var m = SeedUsers.Members; // sam, jordan, priya, lucas, chloe
        var reviewer = SeedUsers.Admins[0].Email;
        var created = now.AddDays(-2);

        Booking Ticket(SeedUsers.SeedUser u, Event ev, int qty, BookingStatus status = BookingStatus.Approved) => new()
        {
            Type = BookingType.Ticket, Status = status, UserId = u.Id, UserEmail = u.Email, UserName = u.DisplayName,
            Event = ev, Start = ev.StartsAt, End = ev.EndsAt, Quantity = qty, TotalPrice = ev.Price * qty, CreatedAt = created,
        };

        Booking Rental(SeedUsers.SeedUser u, Hall h, DateTime start, DateTime end, string purpose,
            BookingStatus status, string? note = null) => new()
        {
            Type = BookingType.HallRental, Status = status, UserId = u.Id, UserEmail = u.Email, UserName = u.DisplayName,
            Hall = h, Start = start, End = end, Quantity = 1, Purpose = purpose, AdminNote = note,
            TotalPrice = h.HourlyRate * (decimal)(end - start).TotalHours, CreatedAt = created,
            ReviewedAt = status is BookingStatus.Approved or BookingStatus.Rejected ? created.AddHours(3) : null,
            ReviewedBy = status is BookingStatus.Approved or BookingStatus.Rejected ? reviewer : null,
        };

        db.Bookings.AddRange(
            // Sam: one ticket inside the 48h window (cannot cancel), others that can be cancelled.
            Ticket(m[0], hackathon, 1),
            Ticket(m[0], basketball, 2),
            Ticket(m[0], gala, 2),
            Ticket(m[0], orchestra, 1, BookingStatus.Cancelled),
            // Jazz Night is nearly sold out (38 of 40) to demo the capacity check.
            Ticket(m[1], jazz, 10), Ticket(m[2], jazz, 10), Ticket(m[3], jazz, 10), Ticket(m[4], jazz, 8),
            Ticket(m[1], careerFair, 1), Ticket(m[2], aiLecture, 1), Ticket(m[3], bands, 4), Ticket(m[4], gala, 2),

            // Hall rentals in every status.
            Rental(m[0], seminar, At(3, 14), At(3, 16), "Study group for the networking final", BookingStatus.Approved),
            Rental(m[3], gymB, At(2, 19), At(2, 21), "Badminton club practice", BookingStatus.Approved),
            Rental(m[1], cafe, At(6, 12), At(6, 14), "Photography club lunch meetup", BookingStatus.Pending),
            Rental(m[2], lecture, At(6, 16), At(6, 18), "Robotics club info session", BookingStatus.Pending),
            // Two pending requests for overlapping slots: approving one makes the other un-approvable (409).
            Rental(m[4], music, At(11, 10), At(11, 12), "Choir rehearsal", BookingStatus.Pending),
            Rental(m[1], music, At(11, 11), At(11, 13), "Band rehearsal", BookingStatus.Pending),
            Rental(m[4], auditorium, At(18, 15), At(18, 17), "Dance team rehearsal", BookingStatus.Rejected,
                "The auditorium is being set up for the Winter Gala that afternoon."),
            Rental(m[0], blackBox, At(20, 10), At(20, 13), "Drama club read-through", BookingStatus.Cancelled));

        await db.SaveChangesAsync();
    }
}
