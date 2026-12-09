using System;

namespace MailsFit;

/// <summary>
/// Base class of every error the client throws: connection failures, timeouts while waiting for a
/// result, and (through <see cref="ApiException"/>) error responses of the API.
/// Cancellation through a <see cref="System.Threading.CancellationToken"/> surfaces as
/// <see cref="OperationCanceledException"/> instead.
/// </summary>
public class MailsFitException : Exception
{
    /// <summary>Creates the exception.</summary>
    public MailsFitException(string message, Exception? innerException = null) : base(message, innerException) { }
}

/// <summary>
/// A request timed out, or a polling helper (<c>VerifyAsync</c> on a pending check,
/// <c>WaitUntilDoneAsync</c>) gave up before the result was ready. The work may still finish on
/// the server; fetch it again by id later.
/// </summary>
public sealed class MailsFitTimeoutException : MailsFitException
{
    /// <summary>Creates the exception.</summary>
    public MailsFitTimeoutException(string message, Exception? innerException = null) : base(message, innerException) { }
}

/// <summary>
/// The API answered with an error status. Thrown as is for statuses without a more specific
/// subclass (for example 409 and 5xx).
/// </summary>
public class ApiException : MailsFitException
{
    /// <summary>Creates the exception.</summary>
    public ApiException(int statusCode, string? code, string message, string? requestId) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        RequestId = requestId;
    }

    /// <summary>HTTP status code.</summary>
    public int StatusCode { get; }

    /// <summary>Stable error code such as <c>insufficient_credits</c>, or null.</summary>
    public string? Code { get; }

    /// <summary>Value of the <c>X-Request-Id</c> response header, or null.</summary>
    public string? RequestId { get; }
}

/// <summary>401: missing, unknown or revoked API key.</summary>
public sealed class AuthenticationException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public AuthenticationException(int statusCode, string? code, string message, string? requestId) : base(statusCode, code, message, requestId) { }
}

/// <summary>402: the credit balance cannot cover the request; nothing was charged.</summary>
public sealed class InsufficientCreditsException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public InsufficientCreditsException(int statusCode, string? code, string message, string? requestId) : base(statusCode, code, message, requestId) { }
}

/// <summary>403: the key lacks a scope, the account email is unconfirmed, or the IP is not allowed.</summary>
public sealed class PermissionException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public PermissionException(int statusCode, string? code, string message, string? requestId) : base(statusCode, code, message, requestId) { }
}

/// <summary>404: wrong id, or it belongs to another account.</summary>
public sealed class NotFoundException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public NotFoundException(int statusCode, string? code, string message, string? requestId) : base(statusCode, code, message, requestId) { }
}

/// <summary>400 or 422: the request is invalid; the message says what is wrong.</summary>
public sealed class ValidationException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public ValidationException(int statusCode, string? code, string message, string? requestId) : base(statusCode, code, message, requestId) { }
}

/// <summary>429: rate limited or a daily limit is used up. Thrown after the client's own retries ran out.</summary>
public sealed class RateLimitException : ApiException
{
    /// <summary>Creates the exception.</summary>
    public RateLimitException(int statusCode, string? code, string message, string? requestId, TimeSpan? retryAfter)
        : base(statusCode, code, message, requestId) => RetryAfter = retryAfter;

    /// <summary>How long the server asked to wait, or null when it did not say.</summary>
    public TimeSpan? RetryAfter { get; }
}
