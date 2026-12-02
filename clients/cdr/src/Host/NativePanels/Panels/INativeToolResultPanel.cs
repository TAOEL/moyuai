using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolResultPanel
    {
        void ApplyCommandResult(ResponseDto response);
    }
}
