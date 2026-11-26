namespace Moyu.Cdr.Shared
{
    public enum RuntimeState
    {
        NoDocument,
        EmptyDocument,
        NoSelection,
        NoTargetObject,
        Detecting,
        Ready,
        Processing,
        Success,
        Error
    }
}
