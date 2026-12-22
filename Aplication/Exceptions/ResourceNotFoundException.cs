namespace Application.Exceptions
{
    public class ResourceNotFoundException : Exception
    {
        public string Code { get; }

        public ResourceNotFoundException(string code, string message) : base(message)
        {
            Code = code;
        }
    }
}
