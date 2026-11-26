using Moyu.Cdr.Host.WebView;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.Docking
{
    public sealed class DebugDockPanelHostFactory : IDockPanelHostFactory
    {
        public IDockPanelHost Create(WebView2Manager? webView2Manager, ILogger logger, object? corelApplication)
        {
            return new DebugDockPanelHost(webView2Manager, logger);
        }
    }
}
