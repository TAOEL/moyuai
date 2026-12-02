using Moyu.Cdr.Host.WebView;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.Docking
{
    public interface IDockPanelHostFactory
    {
        IDockPanelHost Create(WebView2Manager? webView2Manager, ILogger logger, object? corelApplication);
    }
}
