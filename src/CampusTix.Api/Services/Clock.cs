namespace CampusTix.Api.Services;

/// <summary>
/// "Now" in campus-local time. Every date in the database is campus-local wall-clock time,
/// so the 48h cancellation rule must compare against campus time, not the server's clock
/// (Azure App Service runs in UTC). Tests swap in a fixed clock.
/// </summary>
public interface IClock
{
    DateTime Now { get; }
}

public class CampusClock : IClock
{
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;

    public CampusClock(TimeProvider time, IConfiguration config)
    {
        _time = time;
        var zoneId = config["Campus:TimeZone"] ?? "America/Toronto";
        _zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
    }

    public DateTime Now =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _zone).DateTime, DateTimeKind.Unspecified);
}
