namespace SmartHouse.Modules.Execution.Outbox.Exceptions;

public abstract class ExecutionEventDispatchException : Exception
{
    protected ExecutionEventDispatchException(
        string errorCode,
        string message,
        bool permanent,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        IsPermanent = permanent;
    }

    public string ErrorCode { get; }
    public bool IsPermanent { get; }
}

public sealed class ExecutionEventPermanentException
    : ExecutionEventDispatchException
{
    public ExecutionEventPermanentException(
        string errorCode,
        string message,
        Exception? innerException = null)
        : base(errorCode, message, permanent: true, innerException)
    {
    }
}

public sealed class ExecutionEventTransientException
    : ExecutionEventDispatchException
{
    public ExecutionEventTransientException(
        string errorCode,
        string message,
        Exception? innerException = null)
        : base(errorCode, message, permanent: false, innerException)
    {
    }
}
