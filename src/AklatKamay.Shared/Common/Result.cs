namespace AklatKamay.Shared.Common;

public enum ErrorKind { None, Validation, NotFound, RateLimited, ProviderUnavailable, Unexpected }

/// <summary>Success-or-error wrapper used by services and returned as JSON by the API.</summary>
public sealed record Result<T>(bool IsSuccess, T? Value, string? Error, ErrorKind Kind)
{
    public static Result<T> Ok(T value) => new(true, value, null, ErrorKind.None);

    public static Result<T> Fail(string error, ErrorKind kind = ErrorKind.Validation) => new(false, default, error, kind);
}
