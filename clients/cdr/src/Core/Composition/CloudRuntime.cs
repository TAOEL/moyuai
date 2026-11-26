using System;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Core.Composition
{
    // 两个组合根（真实宿主与原生面板预览）必须共享同一个授权门：
    // 否则会出现“一处登录、另一处仍显示未登录”，并重复注册设备。
    public static class CloudRuntime
    {
        public const string DefaultBaseUrl = "http://127.0.0.1:3000";
        public const string ProductId = "prod_moyu";

        private static readonly object Sync = new object();
        private static ICloudAccessGate? _gate;
        private static bool _initialized;

        public static ICloudAccessGate? GetGate(ILogger? logger = null, CloudConfig? cloudConfig = null)
        {
            lock (Sync)
            {
                if (!_initialized)
                {
                    _initialized = true;
                    try
                    {
                        var baseUrl = Environment.GetEnvironmentVariable("MOYU_CLOUD_BASE_URL");
                        if (string.IsNullOrWhiteSpace(baseUrl))
                        {
                            // 阶段一迁移期保留旧变量名，避免老环境突然指向 localhost。
                            baseUrl = Environment.GetEnvironmentVariable("DESIGNSTUDIO_CLOUD_BASE_URL");
                        }
                        if (string.IsNullOrWhiteSpace(baseUrl) && cloudConfig != null)
                        {
                            baseUrl = cloudConfig.BaseUrl;
                        }
                        if (string.IsNullOrWhiteSpace(baseUrl))
                        {
                            baseUrl = DefaultBaseUrl;
                        }
                        var productId = cloudConfig != null && !string.IsNullOrWhiteSpace(cloudConfig.ProductId)
                            ? cloudConfig.ProductId.Trim()
                            : ProductId;
                        _gate = new CloudLicenseService(
                            baseUrl,
                            productId,
                            "0.1.0",
                            deviceName: Environment.MachineName + " / Moyu.Cdr");
                    }
                    catch (Exception exception)
                    {
                        // 会话或设备密钥损坏时不拖垮宿主启动；业务命令会以 CLOUD_NOT_CONFIGURED 拒绝。
                        _gate = null;
                        logger?.Error("Cloud client initialization failed; business commands stay denied.", exception);
                    }
                }
                return _gate;
            }
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                _gate = null;
                _initialized = false;
            }
        }
    }
}
