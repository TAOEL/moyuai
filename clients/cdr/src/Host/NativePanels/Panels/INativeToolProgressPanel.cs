using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolProgressPanel
    {
        void AttachProgressReporter(System.Action<int, int, int?> reporter);

        void ApplyProgress(EventDto dto);
    }
}
