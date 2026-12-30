using AklatKamay.Shared.Common;

namespace AklatKamay.Api.Endpoints;

internal static class ApiResults
{
    public static IResult From<T>(Result<T> result) => Results.Json(result, statusCode: result.Kind switch
    {
        ErrorKind.None => StatusCodes.Status200OK,
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.RateLimited => StatusCodes.Status429TooManyRequests,
        ErrorKind.ProviderUnavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    });

    public static IResult Fail<T>(string error, ErrorKind kind = ErrorKind.Validation) => From(Result<T>.Fail(error, kind));

    public static IResult Ok<T>(T value) => From(Result<T>.Ok(value));

    public static Guid JobId(this HttpRequest request) =>
        Guid.TryParse(request.Headers[ApiHeaders.JobId], out var id) && id != Guid.Empty ? id : Guid.NewGuid();
}
