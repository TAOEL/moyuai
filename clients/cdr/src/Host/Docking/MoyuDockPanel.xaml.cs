using System.Windows.Controls;
using Moyu.Cdr.Host.WebView;

namespace Moyu.Cdr.Host.Docking
{
    public partial class MoyuDockPanel : UserControl
    {
        private readonly WebView2Manager? _webView2Manager;

        public MoyuDockPanel(WebView2Manager? webView2Manager, bool showInitialContent = true)
        {
            InitializeComponent();
            _webView2Manager = webView2Manager;
            if (!showInitialContent)
            {
                return;
            }

            if (_webView2Manager == null)
            {
                ShowFallback();
            }
            else
            {
                ShowWebView();
            }
        }

        public void ShowWebView()
        {
            if (_webView2Manager == null)
            {
                Root.Children.Clear();
                Root.Children.Add(new FallbackPanel());
                return;
            }

            var webView = _webView2Manager.AttachOrCreate();
            if (Root.Children.Count == 1 && ReferenceEquals(Root.Children[0], webView))
            {
                return;
            }

            Root.Children.Clear();
            Root.Children.Add(webView);
        }

        public void ShowFallback()
        {
            Root.Children.Clear();
            Root.Children.Add(new FallbackPanel());
        }

        public void ReleaseWebViewForHiddenPanel(string reason)
        {
            Root.Children.Clear();
            _webView2Manager?.ResetBrowserForRecovery(reason);
        }
    }
}
