namespace Application.Exceptions;

internal static class DomainValidation
{
    public static T Execute<T>(Func<T> action)
    {
        try { return action(); }
        catch (ArgumentException ex) { throw new RequestValidationException("Los datos proporcionados no son válidos.", ex.ParamName, ex); }
    }

    public static void Execute(Action action)
    {
        try { action(); }
        catch (ArgumentException ex) { throw new RequestValidationException("Los datos proporcionados no son válidos.", ex.ParamName, ex); }
    }
}
