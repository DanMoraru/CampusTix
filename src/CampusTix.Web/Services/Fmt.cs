using System.Globalization;
using CampusTix.Shared;

namespace CampusTix.Web.Services;

/// <summary>Small display helpers used by the views.</summary>
public static class Fmt
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-CA");

    public static string Day(DateTime d) => d.ToString("ddd, MMM d", En);
    public static string LongDay(DateTime d) => d.ToString("dddd, MMMM d, yyyy", En);
    public static string Time(DateTime d) => d.ToString("HH:mm", En);

    public static string When(DateTime start, DateTime end) =>
        start.Date == end.Date
            ? $"{Day(start)} · {Time(start)}–{Time(end)}"
            : $"{Day(start)} {Time(start)} – {Day(end)} {Time(end)}";

    public static string Money(decimal amount) => amount == 0 ? "Free" : amount.ToString("C", En);

    public static string StatusClass(BookingStatus s) => s switch
    {
        BookingStatus.Approved => "status-approved",
        BookingStatus.Pending => "status-pending",
        BookingStatus.Rejected => "status-rejected",
        _ => "status-cancelled",
    };

    public static string CategoryClass(string category) => category switch
    {
        "Concerts" => "cat-concerts",
        "Sports" => "cat-sports",
        "Academic" => "cat-academic",
        "Social" => "cat-social",
        _ => "cat-halls",
    };
}
