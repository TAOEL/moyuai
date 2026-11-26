using System;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolRuntimeStatePanel
    {
        event EventHandler? RuntimeStateRefreshRequested;

        string RuntimeStateAction { get; }

        JObject CreateRuntimeStatePayload();

        void SetRuntimeStateRefreshing(bool isRefreshing);

        void ApplyRuntimeState(RuntimeStateResult state, JObject payload);
    }
}
