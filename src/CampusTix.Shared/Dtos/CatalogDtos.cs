using System.ComponentModel.DataAnnotations;

namespace CampusTix.Shared.Dtos;

public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>One row on the browse page: either an event or a hall.</summary>
public class ResourceSummaryDto
{
    public ResourceKind Kind { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string? Venue { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public int Capacity { get; set; }
    /// <summary>Events only: tickets still available.</summary>
    public int? SeatsLeft { get; set; }
    /// <summary>Halls only, when a date filter is set: hours already taken that day.</summary>
    public double? HoursBookedOnDate { get; set; }
    public decimal? Price { get; set; }
    public decimal? HourlyRate { get; set; }
}

public class EventDto
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public int HallId { get; set; }
    public string HallName { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int Capacity { get; set; }
    public int TicketsSold { get; set; }
    public int SeatsLeft => Math.Max(0, Capacity - TicketsSold);
    public decimal Price { get; set; }
    public bool IsActive { get; set; }
}

public class HallDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Location { get; set; } = "";
    public int Capacity { get; set; }
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; }
}

/// <summary>A block of time when a hall is taken (by an event or an approved rental).</summary>
public class BusySlotDto
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public string Label { get; set; } = "";
}

public class HallScheduleDto
{
    public HallDto Hall { get; set; } = new();
    public DateTime Date { get; set; }
    public List<BusySlotDto> Busy { get; set; } = [];
}

public class EventUpsertDto
{
    [Required, StringLength(120, MinimumLength = 3)]
    public string Title { get; set; } = "";

    [StringLength(2000)]
    public string Description { get; set; } = "";

    [Display(Name = "Category")]
    [Range(1, int.MaxValue, ErrorMessage = "Pick a category.")]
    public int CategoryId { get; set; }

    [Display(Name = "Venue")]
    [Range(1, int.MaxValue, ErrorMessage = "Pick a venue.")]
    public int HallId { get; set; }

    [Required, Display(Name = "Starts at")]
    public DateTime StartsAt { get; set; }

    [Required, Display(Name = "Ends at")]
    public DateTime EndsAt { get; set; }

    [Range(1, 10000)]
    public int Capacity { get; set; }

    [Range(0, 10000)]
    public decimal Price { get; set; }

    [Display(Name = "Active (visible to members)")]
    public bool IsActive { get; set; } = true;
}

public class HallUpsertDto
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [StringLength(2000)]
    public string Description { get; set; } = "";

    [Required, StringLength(120)]
    public string Location { get; set; } = "";

    [Range(1, 10000)]
    public int Capacity { get; set; }

    [Range(0, 10000), Display(Name = "Hourly rate")]
    public decimal HourlyRate { get; set; }

    [Display(Name = "Active (bookable by members)")]
    public bool IsActive { get; set; } = true;
}
