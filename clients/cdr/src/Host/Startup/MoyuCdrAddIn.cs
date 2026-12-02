using Moyu.Cdr.Host.Lifecycle;
using Moyu.Cdr.Host.Environment;

namespace Moyu.Cdr.Host.Startup
{
    public sealed class MoyuCdrAddIn
    {
        private readonly PluginLifecycleManager _lifecycleManager = new PluginLifecycleManager();

        public void OnConnection(object corelApplication)
        {
            CorelHostApplicationProvider.Set(corelApplication);
            _lifecycleManager.Start(corelApplication);
        }

        public void ShowPanel()
        {
            _lifecycleManager.ShowPanel();
        }

        public void OnDocumentBeforeClose()
        {
            _lifecycleManager.NotifyDocumentClosing();
        }

        public void OnDocumentActivated()
        {
            _lifecycleManager.NotifyDocumentActivated();
        }

        public void OnSelectionChanged()
        {
            _lifecycleManager.NotifySelectionChanged();
        }

        public void OnApplicationQuit()
        {
            _lifecycleManager.NotifyHostShuttingDown();
            CorelHostApplicationProvider.Clear();
        }

        public void OnDisconnection()
        {
            _lifecycleManager.NotifyHostShuttingDown();
            _lifecycleManager.Dispose();
            CorelHostApplicationProvider.Clear();
        }
    }
}
