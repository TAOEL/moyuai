using Moyu.Cdr.Host.Docking;
using Moyu.Cdr.Host.WebView;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.Addons
{
    internal sealed class AddonDockPanelHostFactory : IDockPanelHostFactory
    {
        public AddonDockPanelHostFactory()
        {
        }

        public IDockPanelHost Create(WebView2Manager? webView2Manager, ILogger logger, object? corelApplication)
        {
            return new AddonDockPanelHost(null, logger);
        }
    }
}
