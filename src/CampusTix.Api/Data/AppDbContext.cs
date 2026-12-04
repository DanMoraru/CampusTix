using CampusTix.Api.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusTix.Api.Data;

/// <summary>
/// The only database context in the solution: ASP.NET Identity tables (users, roles) plus
/// the booking domain. The MVC app never touches the database; it goes through this API.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Hall> Halls => Set<Hall>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b); // Identity tables

        b.Entity<ApplicationUser>().Property(u => u.DisplayName).HasMaxLength(100);

        b.Entity<Category>(e =>
        {
            e.ToTable("Categories");
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Hall>(e =>
        {
            e.ToTable("Halls");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Location).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.HourlyRate).HasPrecision(10, 2);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Event>(e =>
        {
            e.ToTable("Events", t => t.HasCheckConstraint("CK_Events_Times", "[EndsAt] > [StartsAt]"));
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.HasOne(x => x.Category).WithMany(c => c.Events).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Hall).WithMany(h => h.Events).HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
            // Speeds up the "what else is in this hall at that time" check.
            e.HasIndex(x => new { x.HallId, x.StartsAt, x.EndsAt });
        });

        b.Entity<Booking>(e =>
        {
            e.ToTable("Bookings", t => t.HasCheckConstraint("CK_Bookings_Times", "[End] > [Start]"));
            e.Property(x => x.UserId).HasMaxLength(64).IsRequired();
            e.Property(x => x.UserEmail).HasMaxLength(256).IsRequired();
            e.Property(x => x.UserName).HasMaxLength(256);
            e.Property(x => x.Purpose).HasMaxLength(300);
            e.Property(x => x.AdminNote).HasMaxLength(300);
            e.Property(x => x.ReviewedBy).HasMaxLength(256);
            e.Property(x => x.TotalPrice).HasPrecision(10, 2);
            e.HasOne(x => x.Event).WithMany(ev => ev.Bookings).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Hall).WithMany().HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => new { x.HallId, x.Status, x.Start, x.End });
            e.HasIndex(x => new { x.EventId, x.Status });
        });
    }
}
