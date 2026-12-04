using CampusTix.Shared;
using Microsoft.AspNetCore.Identity;

namespace CampusTix.Api.Models;

// All DateTime values are campus-local wall-clock time (see IClock), never UTC.

/// <summary>ASP.NET Identity user (Member or Admin role).</summary>
public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Event> Events { get; set; } = [];
}

/// <summary>A rentable space. Events are held in halls, and members can rent them by time slot.</summary>
public class Hall
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Location { get; set; } = "";
    public int Capacity { get; set; }
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Event> Events { get; set; } = [];
}

/// <summary>A ticketed event with a fixed seat capacity, held in one hall.</summary>
public class Event
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public int HallId { get; set; }
    public Hall? Hall { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int Capacity { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Booking> Bookings { get; set; } = [];
}

/// <summary>
/// Either a ticket purchase (EventId set, approved immediately) or a hall rental request
/// (HallId set, Pending until an admin approves or rejects it).
/// </summary>
public class Booking
{
    public int Id { get; set; }
    public BookingType Type { get; set; }
    public BookingStatus Status { get; set; }

    // Who booked. Users live in the MVC app's Identity tables, so we keep a copy of the
    // email/name here instead of a foreign key.
    public string UserId { get; set; } = "";
    public string UserEmail { get; set; } = "";
    public string UserName { get; set; } = "";

    public int? EventId { get; set; }
    public Event? Event { get; set; }
    public int? HallId { get; set; }
    public Hall? Hall { get; set; }

    /// <summary>For tickets: copied from the event. For rentals: the requested slot.</summary>
    public DateTime Start { get; set; }
    public DateTime End { get; set; }

    public int Quantity { get; set; } = 1;
    public decimal TotalPrice { get; set; }
    public string? Purpose { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public string? AdminNote { get; set; }
}
