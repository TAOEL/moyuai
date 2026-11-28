using System;
using Moyu.Cdr.Cloud.Modules;

namespace Moyu.Cdr.Cloud
{
    // 进程内唯一的云授权门。真实宿主（Core）和 AddonShell 的“检查更新”
    // 都必须从这里拿同一个 ICloudAccessGate，避免两处各自初始化会话/设备。
    public static class CloudGateRuntime
    {
        public const string DefaultBaseUrl = CloudEndpointConfig.DefaultBaseUrl;
        public const string DefaultProductId = CloudEndpointConfig.DefaultProductId;

        private static readonly object Sync = new object();
        private static ICloudAccessGate _gate;
        private static bool _initialized;
        private static string _baseUrl;
        private static string _productId;
        private static Exception _initializationError;
        private static Func<string, string, string, string, ICloudAccessGate> _factoryForTests;

        public static ICloudAccessGate GetGate(
            string baseUrl = null,
            string productId = null,
            string appVersion = "0.1.0",
            string deviceName = null,
            Action<Exception> onError = null)
        {
            // 这里不再读取环境变量：所有调用方必须先走 CloudEndpointConfig。
            // 这里是最后一道身份闸门，传入值必须是已规范化结果。
            var requestedBaseUrl = CloudEndpointConfig.NormalizeBaseUrl(
                baseUrl ?? DefaultBaseUrl,
                "CloudGateRuntime");
            var requestedProductId = CloudEndpointConfig.NormalizeProductId(
                productId,
                "CloudGateRuntime");

            lock (Sync)
            {
                if (!_initialized)
                {
                    _initialized = true;
                    _baseUrl = requestedBaseUrl;
                    _productId = requestedProductId;
                    try
                    {
                        var factory = _factoryForTests ?? CreateDefaultGate;
                        var gate = factory(
                            requestedBaseUrl,
                            requestedProductId,
                            string.IsNullOrWhiteSpace(appVersion) ? "0.1.0" : appVersion,
                            string.IsNullOrWhiteSpace(deviceName)
                                ? Environment.MachineName + " / Moyu.Cdr"
                                : deviceName);
                        if (gate == null)
                        {
                            throw new InvalidOperationException("Cloud gate factory returned null");
                        }
                        if (!string.Equals(gate.BaseUrl, requestedBaseUrl, StringComparison.Ordinal) ||
                            !string.Equals(gate.ProductId, requestedProductId, StringComparison.Ordinal))
                        {
                            throw new InvalidOperationException(
                                "Cloud gate factory returned a gate with a different identity");
                        }
                        _gate = gate;
                    }
                    catch (Exception exception)
                    {
                        // 会话或设备密钥损坏时不拖垮宿主启动；调用方按 null 拒绝业务。
                        _gate = null;
                        _initializationError = exception;
                        onError?.Invoke(exception);
                    }
                }

                if (_initializationError != null)
                {
                    // 初始化失败后本进程不再重试，避免换一套身份继续运行。
                    return null;
                }

                if (!string.Equals(requestedBaseUrl, _baseUrl, StringComparison.Ordinal))
                {
                    throw new CloudGateIdentityMismatchException(
                        "Cloud gate endpoint mismatch: initialized=" + _baseUrl +
                        "; requested=" + requestedBaseUrl);
                }
                if (!string.Equals(requestedProductId, _productId, StringComparison.Ordinal))
                {
                    throw new CloudGateIdentityMismatchException(
                        "Cloud gate productId mismatch: initialized=" + _productId +
                        "; requested=" + requestedProductId);
                }

                return _gate;
            }
        }

        // 更新下载客户端只能从已有 gate 取得 BaseUrl，避免“会话在 A、下载发往 B”。
        public static CloudApiClient CreateApiClient(ICloudAccessGate gate)
        {
            if (gate == null)
            {
                throw new ArgumentNullException(nameof(gate));
            }
            return new CloudApiClient(gate.BaseUrl);
        }

        internal static void SetFactoryForTests(
            Func<string, string, string, string, ICloudAccessGate> factory)
        {
            lock (Sync)
            {
                _factoryForTests = factory;
            }
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                _gate = null;
                _initialized = false;
                _baseUrl = null;
                _productId = null;
                _initializationError = null;
                _factoryForTests = null;
            }
        }

        private static ICloudAccessGate CreateDefaultGate(
            string baseUrl,
            string productId,
            string appVersion,
            string deviceName)
        {
            return new CloudLicenseService(
                baseUrl,
                productId,
                appVersion,
                deviceName: deviceName);
        }
    }

    public sealed class CloudGateIdentityMismatchException : InvalidOperationException
    {
        public CloudGateIdentityMismatchException(string message)
            : base(message)
        {
        }
    }
}
