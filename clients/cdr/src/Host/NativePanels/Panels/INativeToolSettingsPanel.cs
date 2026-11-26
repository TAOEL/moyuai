using System.Collections.Generic;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolSettingsPanel
    {
        void ApplySettings(IReadOnlyDictionary<string, string> settings);

        Dictionary<string, string> CaptureSettings();
    }
}
