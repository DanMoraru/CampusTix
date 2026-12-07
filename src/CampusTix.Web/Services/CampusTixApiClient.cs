using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;

namespace CampusTix.Web.Services;

/// <summary>An API call that failed. <see cref="Message"/> is the API's human-readable reason.</summary>
public class ApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public bool IsConflict => Status == HttpStatusCode.Conflict;
    /// <summary>400 or 409: the user can fix it (show the message on the page).</summary>
    public bool IsUserError => Status is HttpStatusCode.BadRequest or HttpStatusCode.Conflict;
}

public interface ICampusTixApiClient
{
    // Auth (anonymous calls: no bearer token yet)
    Task<TokenResponse> LoginAsync(LoginRequest request);
    Task<TokenResponse> RegisterAsync(RegisterRequest request);

    // Catalog
    Task<List<CategoryDto>> GetCategoriesAsync();
    Task<List<ResourceSummaryDto>> GetResourcesAsync(string? q, int? categoryId, ResourceKind? kind, DateTime? date);
    Task<EventDto?> GetEventAsync(int id);
    Task<List<HallDto>> GetHallsAsync();
    Task<HallScheduleDto?> GetHallScheduleAsync(int id, DateTime date);

    // Member bookings
    Task<List<BookingDto>> GetMyBookingsAsync();
    Task<BookingDto> BookTicketsAsync(TicketBookingRequest request);
    Task<BookingDto> RequestHallAsync(HallRentalRequest request);
    Task<BookingDto> CancelBookingAsync(int id);

    // Admin
    Task<List<EventDto>> AdminGetEventsAsync();
    Task<EventDto?> AdminGetEventAsync(int id);
    Task<EventDto> AdminCreateEventAsync(EventUpsertDto dto);
    Task<EventDto> AdminUpdateEventAsync(int id, EventUpsertDto dto);
    Task AdminDeleteEventAsync(int id);
    Task<List<HallDto>> AdminGetHallsAsync();
    Task<HallDto?> AdminGetHallAsync(int id);
    Task<HallDto> AdminCreateHallAsync(HallUpsertDto dto);
    Task<HallDto> AdminUpdateHallAsync(int id, HallUpsertDto dto);
    Task AdminDeleteHallAsync(int id);
    Task<List<BookingDto>> AdminGetBookingsAsync(DateTime month, BookingType? type = null, BookingStatus? status = null);
    Task<List<BookingDto>> AdminGetPendingAsync();
    Task<BookingDto> AdminApproveAsync(int id, string? note);
    Task<BookingDto> AdminRejectAsync(int id, string? note);
}

/// <summary>Typed HttpClient for the CampusTix WebAPI. The bearer token is added by <see cref="ApiTokenHandler"/>.</summary>
public class CampusTixApiClient(HttpClient http) : ICampusTixApiClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public Task<TokenResponse> LoginAsync(LoginRequest request) => SendAsync<TokenResponse>(HttpMethod.Post, "api/auth/token", request);
    public Task<TokenResponse> RegisterAsync(RegisterRequest request) => SendAsync<TokenResponse>(HttpMethod.Post, "api/auth/register", request);

    public Task<List<CategoryDto>> GetCategoriesAsync() => GetAsync<List<CategoryDto>>("api/categories");

    public Task<List<ResourceSummaryDto>> GetResourcesAsync(string? q, int? categoryId, ResourceKind? kind, DateTime? date)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) query.Add("q=" + Uri.EscapeDataString(q.Trim()));
        if (categoryId is not null) query.Add("categoryId=" + categoryId);
        if (kind is not null) query.Add("kind=" + kind);
        if (date is not null) query.Add("date=" + date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return GetAsync<List<ResourceSummaryDto>>("api/resources" + (query.Count > 0 ? "?" + string.Join('&', query) : ""));
    }

    public Task<EventDto?> GetEventAsync(int id) => GetOrNullAsync<EventDto>($"api/events/{id}");
    public Task<List<HallDto>> GetHallsAsync() => GetAsync<List<HallDto>>("api/halls");
    public Task<HallScheduleDto?> GetHallScheduleAsync(int id, DateTime date) =>
        GetOrNullAsync<HallScheduleDto>($"api/halls/{id}/schedule?date={date:yyyy-MM-dd}");

    public Task<List<BookingDto>> GetMyBookingsAsync() => GetAsync<List<BookingDto>>("api/bookings/mine");
    public Task<BookingDto> BookTicketsAsync(TicketBookingRequest request) => SendAsync<BookingDto>(HttpMethod.Post, "api/bookings/tickets", request);
    public Task<BookingDto> RequestHallAsync(HallRentalRequest request) => SendAsync<BookingDto>(HttpMethod.Post, "api/bookings/rentals", request);
    public Task<BookingDto> CancelBookingAsync(int id) => SendAsync<BookingDto>(HttpMethod.Post, $"api/bookings/{id}/cancel", null);

    public Task<List<EventDto>> AdminGetEventsAsync() => GetAsync<List<EventDto>>("api/admin/events");
    public Task<EventDto?> AdminGetEventAsync(int id) => GetOrNullAsync<EventDto>($"api/admin/events/{id}");
    public Task<EventDto> AdminCreateEventAsync(EventUpsertDto dto) => SendAsync<EventDto>(HttpMethod.Post, "api/admin/events", dto);
    public Task<EventDto> AdminUpdateEventAsync(int id, EventUpsertDto dto) => SendAsync<EventDto>(HttpMethod.Put, $"api/admin/events/{id}", dto);
    public Task AdminDeleteEventAsync(int id) => SendAsync<object>(HttpMethod.Delete, $"api/admin/events/{id}", null);

    public Task<List<HallDto>> AdminGetHallsAsync() => GetAsync<List<HallDto>>("api/admin/halls");
    public Task<HallDto?> AdminGetHallAsync(int id) => GetOrNullAsync<HallDto>($"api/admin/halls/{id}");
    public Task<HallDto> AdminCreateHallAsync(HallUpsertDto dto) => SendAsync<HallDto>(HttpMethod.Post, "api/admin/halls", dto);
    public Task<HallDto> AdminUpdateHallAsync(int id, HallUpsertDto dto) => SendAsync<HallDto>(HttpMethod.Put, $"api/admin/halls/{id}", dto);
    public Task AdminDeleteHallAsync(int id) => SendAsync<object>(HttpMethod.Delete, $"api/admin/halls/{id}", null);

    public Task<List<BookingDto>> AdminGetBookingsAsync(DateTime month, BookingType? type = null, BookingStatus? status = null)
    {
        var url = $"api/admin/bookings?month={month:yyyy-MM}";
        if (type is not null) url += "&type=" + type;
        if (status is not null) url += "&status=" + status;
        return GetAsync<List<BookingDto>>(url);
    }

    public Task<List<BookingDto>> AdminGetPendingAsync() => GetAsync<List<BookingDto>>("api/admin/bookings/pending");
    public Task<BookingDto> AdminApproveAsync(int id, string? note) =>
        SendAsync<BookingDto>(HttpMethod.Post, $"api/admin/bookings/{id}/approve", new ReviewRequest { Note = note });
    public Task<BookingDto> AdminRejectAsync(int id, string? note) =>
        SendAsync<BookingDto>(HttpMethod.Post, $"api/admin/bookings/{id}/reject", new ReviewRequest { Note = note });

    // ------------------------------------------------------------------ plumbing

    private async Task<T> GetAsync<T>(string url)
    {
        using var response = await http.GetAsync(url);
        await EnsureSuccessAsync(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private async Task<T?> GetOrNullAsync<T>(string url) where T : class
    {
        using var response = await http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>(Json);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        using var response = await http.SendAsync(request);
        await EnsureSuccessAsync(response);
        if (response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object)) return default!;
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>Turns an error response into an <see cref="ApiException"/> carrying the API's ProblemDetails "detail".</summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session with the booking service expired. Please sign in again.",
            HttpStatusCode.Forbidden => "You are not allowed to do that.",
            HttpStatusCode.NotFound => "That item no longer exists.",
            _ => "The booking service returned an error.",
        };
        try
        {
            var text = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrWhiteSpace(text) && text.TrimStart().StartsWith('{'))
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } d)
                    message = d;
                else if (doc.RootElement.TryGetProperty("errors", out var errors))
                    message = string.Join(" ", errors.EnumerateObject().SelectMany(p => p.Value.EnumerateArray().Select(v => v.GetString())));
            }
            else if (!string.IsNullOrWhiteSpace(text) && text.Length < 300)
                message = text.Trim('"');
        }
        catch (JsonException) { /* keep the generic message */ }

        throw new ApiException(response.StatusCode, message);
    }
}
