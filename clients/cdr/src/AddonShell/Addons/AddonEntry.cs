using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Moyu.Cdr.Cloud.Modules;
using System.Windows.Input;
using System.Windows.Media;

namespace Moyu.Cdr.AddonShell.Addons
{
    public sealed class AddonEntry : UserControl, IDisposable
    {
        private object? _corelApplication;
        private bool _loaded;
        private bool _disposed;

        public AddonEntry()
            : this(null)
        {
        }

        public AddonEntry(object? corelApplication)
        {
            _corelApplication = corelApplication;
            MinHeight = 30;
            MaxHeight = 30;
            Height = 30;
            MinWidth = 34;
            MaxWidth = 40;
            Width = 38;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            WriteMarker("shell-loaded");
            Content = CreateIconEntry();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            WriteMarker("shell-unloaded");
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            _corelApplication = null;
            WriteMarker("shell-disposed");
        }

        private UIElement CreateIconEntry()
        {
            var button = new Button
            {
                Width = 32,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(2),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = "打开 Moyu.Cdr 悬浮 Dock",
                Cursor = Cursors.Hand,
                Content = CreateMoyuIcon()
            };
            button.Click += OnEntryButtonClick;
            return button;
        }

        private static UIElement CreateMoyuIcon()
        {
            var group = new Grid
            {
                Width = 24,
                Height = 24
            };

            group.Children.Add(new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(22, 25, 30)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(139, 216, 45)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            group.Children.Add(new TextBlock
            {
                Text = "企",
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(139, 216, 45)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            return group;
        }

        private void OnEntryButtonClick(object sender, RoutedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            WriteMarker("shell-click");
            try
            {
                var hostPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Addons", "Moyu.Cdr", "Moyu.Cdr.Host.dll");
                if (!File.Exists(hostPath))
                {
                    hostPath = Path.Combine(Path.GetDirectoryName(typeof(AddonEntry).Assembly.Location) ?? AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll");
                }

                var hostDirectory = Path.GetDirectoryName(hostPath) ?? AppDomain.CurrentDomain.BaseDirectory;
                EnsureHostAssemblyResolver(hostDirectory);

                // T4-06：可变目录中的 Host 程序集必须先过安装记录 -> package hash
                // -> Manifest 签名/keyring -> DLL hash 门禁；缺任一信任材料都拒绝加载。
                var trustDirectory = Path.Combine(hostDirectory, "Trust");
                var verifiedHostPath = ModuleLoadGate.VerifyInstalledAssemblyFromCache(
                    hostDirectory,
                    "Moyu.Cdr.Host.dll",
                    Path.Combine(trustDirectory, "keyring-cache.json"),
                    Path.Combine(trustDirectory, "root-keys.json"),
                    true,
                    DateTime.UtcNow);
                var assembly = Assembly.LoadFrom(verifiedHostPath);
                var type = assembly.GetType("Moyu.Cdr.Host.Addons.AddonEntry", throwOnError: true);
                var method = type.GetMethod(
                    "ShowFromExternal",
                    BindingFlags.Public | BindingFlags.Static,
                    binder: null,
                    types: new[] { typeof(string), typeof(object) },
                    modifiers: null);
                if (method == null)
                {
                    method = type.GetMethod("ShowFromExternal", BindingFlags.Public | BindingFlags.Static);
                }

                if (method == null)
                {
                    throw new MissingMethodException(type.FullName, "ShowFromExternal");
                }

                if (method.GetParameters().Length == 2)
                {
                    method.Invoke(null, new object?[] { "/", _corelApplication });
                }
                else
                {
                    method.Invoke(null, new object[] { "/" });
                }

                WriteMarker("shell-host-show-called");
            }
            catch (Exception ex)
            {
                WriteMarker("shell-error:" + ex.GetType().FullName + ":" + ex.Message);
            }
        }

        private static readonly object ResolverLock = new object();
        private static ResolveEventHandler? s_resolver;
        private static string? s_resolverHostDirectory;

        // AddonShell 会在同一次 CDR 会话里被反复点击；只注册一次解析器，
        // 避免每次点击都往 AppDomain 追加处理器导致泄漏。
        private static void EnsureHostAssemblyResolver(string hostDirectory)
        {
            lock (ResolverLock)
            {
                if (s_resolver != null && string.Equals(s_resolverHostDirectory, hostDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                if (s_resolver != null)
                {
                    AppDomain.CurrentDomain.AssemblyResolve -= s_resolver;
                }
                s_resolverHostDirectory = hostDirectory;
                s_resolver = (resolveSender, resolveArgs) =>
                {
                    var requested = new AssemblyName(resolveArgs.Name);
                    var candidate = Path.Combine(hostDirectory, requested.Name + ".dll");
                    return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
                };
                AppDomain.CurrentDomain.AssemblyResolve += s_resolver;
            }
        }

        private static void WriteMarker(string state)
        {
            if (!ShouldWriteMarker(state))
            {
                return;
            }

            try
            {
                var root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Moyu.Cdr",
                    "Logs");
                Directory.CreateDirectory(root);
                var path = Path.Combine(root, "coreldraw-addon-shell.log");
                File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + state + Environment.NewLine);
            }
            catch
            {
            }
        }

        private static bool ShouldWriteMarker(string state)
        {
            if (string.Equals(
                Environment.GetEnvironmentVariable("MOYU_ADDON_ENTRY_LOG"),
                "1",
                StringComparison.Ordinal))
            {
                return true;
            }

            return state.StartsWith("shell-click", StringComparison.Ordinal) ||
                state.StartsWith("shell-host", StringComparison.Ordinal) ||
                state.StartsWith("shell-error", StringComparison.Ordinal);
        }
    }
}
