using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Api.Services;

public enum BookingError
{
    NotFound,
    Validation,
    Conflict,
    Forbidden
}

/// <summary>A business-rule failure. Mapped to an HTTP status by <see cref="BookingExceptionHandler"/>.</summary>
public class BookingException(BookingError error, string message) : Exception(message)
{
    public BookingError Error { get; } = error;

    public static BookingException NotFound(string what) => new(BookingError.NotFound, $"{what} was not found.");
    public static BookingException Invalid(string message) => new(BookingError.Validation, message);
    public static BookingException Conflict(string message) => new(BookingError.Conflict, message);
    public static BookingException Forbidden(string message) => new(BookingError.Forbidden, message);
}

/// <summary>Turns <see cref="BookingException"/> into a ProblemDetails response (404 / 400 / 409 / 403).</summary>
public class BookingExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (exception is not BookingException ex) return false;

        var (status, title) = ex.Error switch
        {
            BookingError.NotFound => (StatusCodes.Status404NotFound, "Not found"),
            BookingError.Conflict => (StatusCodes.Status409Conflict, "Booking conflict"),
            BookingError.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden"),
            _ => (StatusCodes.Status400BadRequest, "Invalid request"),
        };

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = ex.Message },
            Exception = ex,
        });
    }
}
