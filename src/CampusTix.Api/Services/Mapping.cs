using CampusTix.Api.Models;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;

namespace CampusTix.Api.Services;

public static class Mapping
{
    public static BookingDto ToDto(this Booking b, DateTime now) => new()
    {
        Id = b.Id,
        Type = b.Type,
        Status = b.Status,
        UserId = b.UserId,
        UserEmail = b.UserEmail,
        UserName = b.UserName,
        EventId = b.EventId,
        HallId = b.HallId,
        ResourceName = b.Type == BookingType.Ticket ? b.Event?.Title ?? "" : b.Hall?.Name ?? "",
        Venue = b.Type == BookingType.Ticket ? b.Event?.Hall?.Name : b.Hall?.Location,
        Start = b.Start,
        End = b.End,
        Quantity = b.Quantity,
        TotalPrice = b.TotalPrice,
        Purpose = b.Purpose,
        AdminNote = b.AdminNote,
        CreatedAt = b.CreatedAt,
        CanCancel = b.Status is BookingStatus.Pending or BookingStatus.Approved
                    && b.Start - now >= BookingRules.CancellationNotice,
    };

    public static HallDto ToDto(this Hall h) => new()
    {
        Id = h.Id,
        Name = h.Name,
        Description = h.Description,
        Location = h.Location,
        Capacity = h.Capacity,
        HourlyRate = h.HourlyRate,
        IsActive = h.IsActive,
    };

    /// <summary>Related data an event needs for <see cref="ToDto(Event)"/>.</summary>
    public const string EventIncludes = "Category, Hall, Bookings";

    /// <summary>Related data a booking needs for <see cref="ToDto(Booking, DateTime)"/>.</summary>
    public const string BookingIncludes = "Event.Hall, Hall";

    /// <summary>Event to DTO. Needs Category, Hall and Bookings loaded (see <see cref="EventIncludes"/>).</summary>
    public static EventDto ToDto(this Event e) => new()
    {
        Id = e.Id,
        Title = e.Title,
        Description = e.Description,
        CategoryId = e.CategoryId,
        CategoryName = e.Category?.Name ?? "",
        HallId = e.HallId,
        HallName = e.Hall?.Name ?? "",
        StartsAt = e.StartsAt,
        EndsAt = e.EndsAt,
        Capacity = e.Capacity,
        Price = e.Price,
        IsActive = e.IsActive,
        TicketsSold = e.Bookings
            .Where(b => b.Type == BookingType.Ticket && b.Status == BookingStatus.Approved)
            .Sum(b => b.Quantity),
    };
}
