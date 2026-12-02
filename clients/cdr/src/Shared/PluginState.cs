namespace Moyu.Cdr.Shared
{
    public enum PluginState
    {
        Starting,
        Preheating,
        Ready,
        Busy,
        Recovering,
        Faulted,
        Disposing,
        Disposed
    }
}
