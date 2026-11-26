namespace Moyu.Cdr.Shared
{
    public sealed class RuntimeStateResult
    {
        public RuntimeStateResult(RuntimeState state, string message, string? errorCode = null)
        {
            State = state;
            Message = message;
            ErrorCode = errorCode;
        }

        public RuntimeState State { get; }

        public string Message { get; }

        public string? ErrorCode { get; }

        public bool CanExecute => State == RuntimeState.Ready;

        public bool IsBusy => State == RuntimeState.Detecting || State == RuntimeState.Processing;

        public bool IsTerminal => State == RuntimeState.Success || State == RuntimeState.Error;
    }
}
