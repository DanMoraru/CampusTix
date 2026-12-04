using System.ComponentModel.DataAnnotations;

namespace CampusTix.Shared.Dtos;

public class BookingDto
{
    public int Id { get; set; }
    public BookingType Type { get; set; }
    public BookingStatus Status { get; set; }
    public string UserId { get; set; } = "";
    public string UserEmail { get; set; } = "";
    public string UserName { get; set; } = "";
    public int? EventId { get; set; }
    public int? HallId { get; set; }
    /// <summary>Event title or hall name.</summary>
    public string ResourceName { get; set; } = "";
    public string? Venue { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public int Quantity { get; set; }
    public decimal TotalPrice { get; set; }
    public string? Purpose { get; set; }
    public string? AdminNote { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>True when the member may still cancel (active and at least 48h ahead).</summary>
    public bool CanCancel { get; set; }
}

public class TicketBookingRequest
{
    [Range(1, int.MaxValue)]
    public int EventId { get; set; }

    [Range(1, BookingRules.MaxTicketsPerBooking)]
    public int Quantity { get; set; } = 1;
}

public class HallRentalRequest
{
    [Range(1, int.MaxValue)]
    public int HallId { get; set; }

    [Required]
    public DateTime Start { get; set; }

    [Required]
    public DateTime End { get; set; }

    [Required, StringLength(300, MinimumLength = 3)]
    public string Purpose { get; set; } = "";
}

public class ReviewRequest
{
    [StringLength(300)]
    public string? Note { get; set; }
}
