namespace Application.Exceptions
{
    public class RequestValidationException : Exception
    {
        public string Code { get; }

        public RequestValidationException(string code, string message, Exception? innerException = null)
            : base(message, innerException)
        {
            Code = code;
        }
    }
}
