using Moyu.Cdr.Cloud;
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
            // 主面板和 Dock 必须拿到同一个 CloudLicenseService 实例，否则登录/退出状态会各说各话。
            var cloudGate = CloudGateRuntime.GetGate(onError: exception =>
                logger.Info("Cloud gate unavailable for addon dock: " + exception.Message));
            return new AddonDockPanelHost(null, logger, cloudGate);
        }
    }
}
