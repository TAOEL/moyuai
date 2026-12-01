using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Moyu.Cdr.Host.NativePanels.Fluent;

namespace Moyu.Cdr.HostHarness
{
    /// <summary>
    /// 把 Fluent 工作台面板离屏渲染成 PNG，用于不启动 CorelDRAW 时肉眼验收界面。
    /// 窗口放在屏幕外且不抢焦点，渲染完成后立即关闭。
    /// 额外给一张"弹出提示条"的截图，用于验证 Snackbar 的 Presenter 接线是否真的生效。
    /// </summary>
    internal static class FluentSnapshot
    {
        internal static bool Run(string outputPath, string? toastPath, int width, int height, string? theme)
        {
            var succeeded = true;

            // 面板资源配方在 XAML 解析时按当前主题决定，必须赶在构造面板之前设置。
            ApplyTheme(theme);

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            var panel = new FluentWorkspacePanel();
            var window = new Window
            {
                Content = panel,
                Width = width,
                Height = height,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                Left = -8000,
                Top = -8000,
                Background = Brushes.Black
            };

            window.Show();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (_, __) =>
            {
                timer.Stop();

                try
                {
                    Save(panel, outputPath);
                    Console.WriteLine($"snapshot: {outputPath}");

                    if (toastPath is null)
                    {
                        return;
                    }

                    ShowPreviewToast();

                    var toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                    toastTimer.Tick += (_, ___) =>
                    {
                        toastTimer.Stop();
                        try
                        {
                            Save(panel, toastPath);
                            Console.WriteLine($"snapshot(toast): {toastPath}");
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine(ex);
                            succeeded = false;
                        }
                        finally
                        {
                            window.Close();
                            app.Shutdown();
                        }
                    };
                    toastTimer.Start();

                    return;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    succeeded = false;
                }

                window.Close();
                app.Shutdown();
            };

            timer.Start();
            app.Run();

            return succeeded;
        }

        private static void ApplyTheme(string? theme)
        {
            // NativePanelResourceLoader 是 Host 的 internal 类型，测试宿主用反射调用，避免扩大生产代码可见性。
            var assembly = typeof(FluentWorkspacePanel).Assembly;
            var loaderType = assembly.GetType("Moyu.Cdr.Host.NativePanels.NativePanelResourceLoader", throwOnError: true);
            var modeType = assembly.GetType("Moyu.Cdr.Host.NativePanels.NativePanelThemeMode", throwOnError: true);
            var isLight = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
            var mode = Enum.Parse(modeType!, isLight ? "Light" : "Dark");
            loaderType!.GetMethod("SetTheme", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, new[] { mode });
        }

        private static void ShowPreviewToast()        {
            // FluentSnackbar 是 internal，这里用反射调用，避免为了截图去打开生产代码的可见性。
            var type = typeof(FluentWorkspacePanel)
                .Assembly
                .GetType("Moyu.Cdr.Host.NativePanels.Fluent.FluentSnackbar", throwOnError: true);
            var method = type!.GetMethod("Show", BindingFlags.Static | BindingFlags.NonPublic);
            method!.Invoke(null, new object[] { "示例入口", "「智能对齐与分布」尚未接入 CorelDRAW 执行接口。" });
        }

        private static void Save(FrameworkElement element, string outputPath)
        {
            element.UpdateLayout();

            var width = (int)Math.Ceiling(element.ActualWidth);
            var height = (int)Math.Ceiling(element.ActualHeight);
            if (width <= 0 || height <= 0)
            {
                throw new InvalidOperationException($"面板尺寸无效：{width}x{height}");
            }

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = File.Create(outputPath);
            encoder.Save(stream);
        }
    }
}
