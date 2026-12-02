using System;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Core.Composition
{
    // 两个组合根（真实宿主与原生面板预览）共享 CloudGateRuntime 的同一个
    // 授权门：否则会出现“一处登录、另一处仍显示未登录”，并重复注册设备。
    public static class CloudRuntime
    {
        public const string DefaultBaseUrl = CloudGateRuntime.DefaultBaseUrl;
        public const string ProductId = CloudGateRuntime.DefaultProductId;

        public static ICloudAccessGate? GetGate(
            ILogger? logger = null,
            CloudConfig? cloudConfig = null,
            string? installRoot = null)
        {
            // Host 与 Shell 都从自己的程序集位置推导安装根，再由同一个布局
            // 解析器归一化；不要各自读 AppDomain.BaseDirectory 或猜目录。
            var resolvedInstallRoot = string.IsNullOrWhiteSpace(installRoot)
                ? ModuleLayout.ResolveInstallRootFromAssemblyPath(typeof(CloudRuntime).Assembly.Location)
                : installRoot;
            var endpoint = CloudEndpointConfig.Resolve(
                resolvedInstallRoot,
                cloudConfig?.BaseUrl,
                cloudConfig?.ProductId);
            return CloudGateRuntime.GetGate(
                endpoint.BaseUrl,
                endpoint.ProductId,
                "0.1.0",
                Environment.MachineName + " / Moyu.Cdr",
                exception => logger?.Error(
                    "Cloud client initialization failed; business commands stay denied.",
                    exception));
        }

        internal static void ResetForTests()
        {
            CloudGateRuntime.ResetForTests();
        }
    }
}
