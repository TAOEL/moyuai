using System;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolStatusPanel
    {
        event Action<string, NativeToolStatusKind>? StatusRequested;
    }

    internal enum NativeToolStatusKind
    {
        Neutral,
        Busy,
        Success,
        Error
    }
}
