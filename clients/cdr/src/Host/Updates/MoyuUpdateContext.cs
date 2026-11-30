using System;
using System.IO;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Host.Updates
{
    // T4-09/A+C：面板、右键菜单、后台轮询三处都要“找到安装根 + 读当前版本 + 建 checker”，
    // 统一收在这里，避免三份实现各自漂移（之前就是因为各自写死 .exe 才踩过坑）。
    internal static class MoyuUpdateContext
    {
        internal const string Channel = ReleaseChannels.Trial;

        // 扁平安装的“真正安装根”是 %LOCALAPPDATA%\Moyu.Cdr（App 在这里），
        // 而程序集位于 Program Files 的 Addons 目录下，不能直接拿它的目录当根。
        internal static string ResolveInstallRoot()
        {
            // Host 内也有 Moyu.Cdr.Host.Environment 命名空间，必须写全名避免被遮蔽。
            var localRoot = Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr");
            var settingsPath = Path.Combine(localRoot, "Config", "settings.json");
            if (File.Exists(settingsPath) || Directory.Exists(Path.Combine(localRoot, "App")))
            {
                return localRoot;
            }

            return ModuleLayout.ResolveInstallRootFromAssemblyPath(
                typeof(MoyuUpdateContext).Assembly.Location);
        }

        // 统一读 Host 程序集版本（0.1.2.0 → 0.1.2），保证面板显示与检查请求用的是同一个值。
        internal static string ReadCurrentVersion()
        {
            var version = typeof(MoyuUpdateContext).Assembly.GetName().Version;
            if (version == null) return "未知";
            return version.Major + "." + version.Minor + "." + Math.Max(version.Build, 0);
        }

        internal static string ResolveStatePath(string installRoot)
        {
            return Path.Combine(installRoot, "Config", "update-state.json");
        }

        internal static ReleaseUpdateChecker CreateChecker(string installRoot, out string baseUrl)
        {
            var endpoint = CloudEndpointConfig.Resolve(installRoot);
            baseUrl = endpoint.BaseUrl;
            return new ReleaseUpdateChecker(
                new ReleaseTrustStore(ReleaseRootTrust.LoadDefault()),
                new HttpReleaseFeedSource(
                    endpoint.BaseUrl,
                    15000,
                    IsLoopback(endpoint.BaseUrl)),
                endpoint.ProductId,
                Channel);
        }

        internal static bool IsLoopback(string baseUrl)
        {
            Uri uri;
            return Uri.TryCreate(baseUrl, UriKind.Absolute, out uri) && uri.IsLoopback;
        }

        internal static string ResolveDownloadUrl(string baseUrl, string downloadPath)
        {
            // net48 没有可空注解，这里先归一化成本地非空变量，避免空引用与编译告警。
            var path = downloadPath ?? string.Empty;
            if (path.Length == 0) return null;
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            if (!path.StartsWith("/", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(baseUrl))
            {
                return null;
            }
            return baseUrl.TrimEnd('/') + path;
        }
    }
}
