namespace CampusTix.Shared;

public enum BookingType
{
    Ticket = 0,
    HallRental = 1
}

public enum BookingStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3
}

public enum ResourceKind
{
    Event = 0,
    Hall = 1
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Member = "Member";
}

/// <summary>Business rules shared by the API (enforcement) and the MVC app (display).</summary>
public static class BookingRules
{
    /// <summary>A booking can only be cancelled this far ahead of its start.</summary>
    public static readonly TimeSpan CancellationNotice = TimeSpan.FromHours(48);

    public const int MaxTicketsPerBooking = 10;

    public static readonly TimeSpan MaxRentalLength = TimeSpan.FromHours(12);
}
