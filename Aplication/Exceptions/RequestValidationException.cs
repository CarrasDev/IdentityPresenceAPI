namespace Application.Exceptions;

public sealed class RequestValidationException : ArgumentException
{
    public RequestValidationException(string message, string? paramName = null, Exception? innerException = null)
        : base(message, paramName, innerException) { }
}
