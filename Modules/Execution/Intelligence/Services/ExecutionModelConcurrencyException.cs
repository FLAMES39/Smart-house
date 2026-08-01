namespace SmartHouse.Modules.Execution.Intelligence.Services
{
    public sealed class ExecutionModelConcurrencyException
        : InvalidOperationException
    {
        public ExecutionModelConcurrencyException(string message)
            : base(message)
        {
        }

        public ExecutionModelConcurrencyException(
            string message,
            Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
