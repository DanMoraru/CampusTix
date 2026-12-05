namespace CampusTix.Web.Services;

/// <summary>Campus-local "now" (the server runs in UTC on Azure). Matches the API's clock.</summary>
public class CampusTime(TimeProvider time, IConfiguration config)
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(config["Campus:TimeZone"] ?? "America/Toronto");

    public DateTime Now => TimeZoneInfo.ConvertTime(time.GetUtcNow(), _zone).DateTime;
    public DateTime Today => Now.Date;
}
