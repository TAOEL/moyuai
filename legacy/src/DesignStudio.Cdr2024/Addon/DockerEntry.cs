using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesignStudio.Cdr2024.Host;
using DesignStudio.Cdr2024.Logging;
using DesignStudio.Cdr2024.UI;

namespace DesignStudio.Cdr2024.Addon
{
    // CorelDRAW wpfhost discovers this type through AppUI.xslt hostedType.
    public sealed class DockerEntry : UserControl, IDisposable
    {
        private readonly CdrHostAdapter _host;
        private PocControl _control;
        private bool _disposed;

        public DockerEntry()
            : this(null)
        {
        }

        public DockerEntry(object corelApplication)
        {
            try
            {
                var application = corelApplication ?? ResolveRunningApplication();
                _host = new CdrHostAdapter(application);
                _control = CreateControl();
                Content = _control;
                MinWidth = 320;
                MinHeight = 480;
                Loaded += OnLoaded;
                Unloaded += OnUnloaded;
                PocLog.Info("docker.lifecycle", "DockerEntry constructed; application=" + (application == null ? "null" : "available"));
            }
            catch (Exception exception)
            {
                PocLog.Error("docker.lifecycle", "DockerEntry construction failed.", exception);
                throw;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            if (_control != null)
            {
                _control.RetryRequested -= OnControlRetryRequested;
                _control.ShutdownRequested -= OnControlShutdownRequested;
                _control.Dispose();
                _control = null;
            }
            _host.Dispose();
            _disposed = true;
            PocLog.Info("docker.lifecycle", "DockerEntry disposed.");
        }

        private PocControl CreateControl()
        {
            var control = new PocControl(_host);
            control.RetryRequested += OnControlRetryRequested;
            control.ShutdownRequested += OnControlShutdownRequested;
            return control;
        }

        private async void OnControlRetryRequested(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            var previous = _control;
            var next = CreateControl();
            _control = next;
            Content = next;
            previous.RetryRequested -= OnControlRetryRequested;
            previous.ShutdownRequested -= OnControlShutdownRequested;
            previous.Dispose();
            PocLog.Info("webview.lifecycle", "PocControl rebuilt for WebView2 retry; previous host disposed.");
            await next.StartAsync();
        }

        private void OnControlShutdownRequested(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            var previous = _control;
            _control = null;
            Content = BuildClosedPanel();
            if (previous != null)
            {
                previous.RetryRequested -= OnControlRetryRequested;
                previous.ShutdownRequested -= OnControlShutdownRequested;
                previous.Dispose();
            }
            PocLog.Info("docker.lifecycle", "Panel shutdown requested; WebView2 disposed; reopen affordance shown.");
        }

        private FrameworkElement BuildClosedPanel()
        {
            var panel = new Grid { Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)) };
            var stack = new StackPanel
            {
                MaxWidth = 360,
                Margin = new Thickness(20),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(new TextBlock
            {
                Text = "DESIGN STUDIO 已关闭",
                Foreground = Brushes.White,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = "WebView2 与 Bridge 已释放；可随时重新打开。",
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            var reopen = new Button
            {
                Content = "重新打开面板",
                Margin = new Thickness(0, 14, 0, 0),
                Padding = new Thickness(14, 7, 14, 7),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(20, 184, 166)),
                Foreground = new SolidColorBrush(Color.FromRgb(5, 43, 41)),
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold
            };
            reopen.Click += OnReopenClick;
            stack.Children.Add(reopen);
            panel.Children.Add(stack);
            return panel;
        }

        private async void OnReopenClick(object sender, RoutedEventArgs e)
        {
            if (_disposed || _control != null)
            {
                return;
            }

            _control = CreateControl();
            Content = _control;
            PocLog.Info("docker.lifecycle", "Panel reopened; new PocControl and WebView2 host created.");
            await _control.StartAsync();
        }

        private async void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (!_disposed && _control != null)
            {
                await _control.StartAsync();
            }
        }

        private void OnUnloaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_control != null)
            {
                _control.Shutdown();
            }
            PocLog.Info("docker.lifecycle", "DockerEntry unloaded; browser and events released.");
        }

        private static object ResolveRunningApplication()
        {
            try
            {
                return Marshal.GetActiveObject("CorelDRAW.Application.25");
            }
            catch (Exception exception)
            {
                PocLog.Error("docker.lifecycle", "Marshal.GetActiveObject fallback failed.", exception);
                return null;
            }
        }
    }
}
