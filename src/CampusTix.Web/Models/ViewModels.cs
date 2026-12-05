using System.ComponentModel.DataAnnotations;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;

namespace CampusTix.Web.Models;

public class ErrorViewModel
{
    public string? RequestId { get; set; }
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}

// ---------------------------------------------------------------- account

public class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class RegisterViewModel
{
    [Required, StringLength(100, MinimumLength = 2), Display(Name = "Full name")]
    public string DisplayName { get; set; } = "";

    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Display(Name = "Confirm password")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

// ---------------------------------------------------------------- member

public class BrowseViewModel
{
    public string? Q { get; set; }
    /// <summary>"" = everything, "events", "halls", or a category id.</summary>
    public string? Show { get; set; }
    [DataType(DataType.Date)]
    public DateTime? Date { get; set; }
    public List<CategoryDto> Categories { get; set; } = [];
    public List<ResourceSummaryDto> Results { get; set; } = [];
}

public class EventPageViewModel
{
    public EventDto Event { get; set; } = new();
    [Range(1, BookingRules.MaxTicketsPerBooking)]
    public int Quantity { get; set; } = 1;
}

public class HallPageViewModel
{
    public HallScheduleDto Schedule { get; set; } = new();
    public RentalForm Form { get; set; } = new();
}

public class RentalForm
{
    public int HallId { get; set; }

    [Required, DataType(DataType.Date)]
    public DateOnly Date { get; set; }

    [Required, Display(Name = "From"), DataType(DataType.Time)]
    public TimeOnly StartTime { get; set; } = new(10, 0);

    [Required, Display(Name = "To"), DataType(DataType.Time)]
    public TimeOnly EndTime { get; set; } = new(12, 0);

    [Required, StringLength(300, MinimumLength = 3), Display(Name = "What is it for?")]
    public string Purpose { get; set; } = "";
}

public class MyBookingsViewModel
{
    public List<BookingDto> Upcoming { get; set; } = [];
    public List<BookingDto> Past { get; set; } = [];
}

// ---------------------------------------------------------------- admin

public class DashboardViewModel
{
    public List<BookingDto> Pending { get; set; } = [];
    public List<EventDto> UpcomingEvents { get; set; } = [];
    public int UpcomingEventCount { get; set; }
    public int HallCount { get; set; }
    public int TicketsThisMonth { get; set; }
}

public class EventFormViewModel
{
    public int? Id { get; set; }
    public EventUpsertDto Event { get; set; } = new();
    public int TicketsSold { get; set; }
    public List<CategoryDto> Categories { get; set; } = [];
    public List<HallDto> Halls { get; set; } = [];
}

public class HallFormViewModel
{
    public int? Id { get; set; }
    public HallUpsertDto Hall { get; set; } = new();
}

public class CalendarViewModel
{
    public DateTime Month { get; set; }
    public BookingType? Type { get; set; }
    public List<BookingDto> Bookings { get; set; } = [];
    public DateTime Today { get; set; }
}
