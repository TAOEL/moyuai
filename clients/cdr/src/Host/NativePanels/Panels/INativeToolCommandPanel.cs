using System;
using Newtonsoft.Json.Linq;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal interface INativeToolCommandPanel
    {
        event EventHandler? ExecuteRequested;

        event EventHandler? CancelRequested;

        string Action { get; }

        JObject CreatePayload();

        void SetExecuting(bool isExecuting);
    }
}
