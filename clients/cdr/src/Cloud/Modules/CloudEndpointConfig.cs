using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // 统一后的云端身份。BaseUrl 已规范化，ProductId 已去空白；
    // 调用方不得各自再解释环境变量或 settings.json。
    public sealed class CloudEndpoint
    {
        public CloudEndpoint(string baseUrl, string productId)
        {
            BaseUrl = baseUrl;
            ProductId = productId;
        }

        public string BaseUrl { get; }
        public string ProductId { get; }
    }

    // 进程内唯一的 endpoint/productId 解析入口。优先级固定为：
    // MOYU_CLOUD_BASE_URL > MOYU_CLOUD_URL > DESIGNSTUDIO_CLOUD_BASE_URL
    // > <installRoot>\Config\settings.json 的 Cloud 段
    // > cloudConfig 兼容回退（仅 settings 文件不存在时）
    // > 产品默认值。
    public static class CloudEndpointConfig
    {
        public const string DefaultBaseUrl = "http://127.0.0.1:3000";
        public const string DefaultProductId = "prod_moyu";

        public const string BaseUrlEnvName = "MOYU_CLOUD_BASE_URL";
        public const string UrlEnvName = "MOYU_CLOUD_URL";
        public const string LegacyBaseUrlEnvName = "DESIGNSTUDIO_CLOUD_BASE_URL";

        private sealed class SettingsSnapshot
        {
            public bool Exists;
            public bool CloudSectionPresent;
            public string BaseUrl;
            public string ProductId;
        }

        public static CloudEndpoint Resolve(
            string installRoot,
            string cloudConfigBaseUrl = null,
            string cloudConfigProductId = null)
        {
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                throw new ArgumentException("installRoot is required", nameof(installRoot));
            }

            var settings = ReadSettings(installRoot);
            var environmentBaseUrl = FirstEnvironmentBaseUrl();
            string baseUrl;
            if (!string.IsNullOrWhiteSpace(environmentBaseUrl))
            {
                // 环境变量是显式部署覆盖项；非法时直接失败，不向后回退。
                baseUrl = NormalizeBaseUrl(environmentBaseUrl, "environment");
            }
            else if (settings.Exists)
            {
                // settings 存在时只认 settings；即使 Cloud 段缺失，也走产品默认，
                // 不允许改用 cloudConfig，避免 Host/Shell 读到两套身份。
                if (settings.CloudSectionPresent && string.IsNullOrWhiteSpace(settings.BaseUrl))
                {
                    throw new InvalidOperationException(
                        "Cloud.BaseUrl is required when Cloud section exists: "
                        + GetSettingsPath(installRoot));
                }
                baseUrl = settings.BaseUrl ?? DefaultBaseUrl;
            }
            else
            {
                baseUrl = string.IsNullOrWhiteSpace(cloudConfigBaseUrl)
                    ? DefaultBaseUrl
                    : NormalizeBaseUrl(cloudConfigBaseUrl, "cloudConfig");
            }

            string productId;
            if (settings.Exists)
            {
                productId = string.IsNullOrWhiteSpace(settings.ProductId)
                    ? DefaultProductId
                    : NormalizeProductId(settings.ProductId, "settings.json");
            }
            else if (!string.IsNullOrWhiteSpace(cloudConfigProductId))
            {
                productId = NormalizeProductId(cloudConfigProductId, "cloudConfig");
            }
            else
            {
                productId = DefaultProductId;
            }

            return new CloudEndpoint(
                NormalizeBaseUrl(baseUrl, "resolved BaseUrl"),
                productId);
        }

        // 只读解析，供测试和诊断复用；安装根必须由调用方明确给出。
        public static string GetSettingsPath(string installRoot)
        {
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                throw new ArgumentException("installRoot is required", nameof(installRoot));
            }
            return Path.Combine(Path.GetFullPath(installRoot), "Config", "settings.json");
        }

        public static string NormalizeBaseUrl(string value, string source = "endpoint")
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Cloud base URL is required: " + source, nameof(value));
            }

            Uri uri;
            try
            {
                uri = new Uri(value.Trim(), UriKind.Absolute);
            }
            catch (UriFormatException exception)
            {
                throw new ArgumentException("Cloud base URL is not an absolute URI: " + source, nameof(value), exception);
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Cloud base URL must use http or https: " + source, nameof(value));
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new ArgumentException("Cloud base URL must not contain userinfo: " + source, nameof(value));
            }
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new ArgumentException("Cloud base URL must not contain query or fragment: " + source, nameof(value));
            }
            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && !uri.IsLoopback)
            {
                throw new ArgumentException("Non-loopback Cloud base URL must use https: " + source, nameof(value));
            }

            // 保留实际 API 路径；只去掉末尾斜杠，避免与 CloudApiClient 的相对路径拼接产生双斜杠。
            var normalized = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new ArgumentException("Cloud base URL is empty after normalization: " + source, nameof(value));
            }
            return normalized;
        }

        public static string NormalizeProductId(string value, string source = "productId")
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? DefaultProductId : value.Trim();
            if (normalized.Length > 128)
            {
                throw new ArgumentException("Cloud productId is too long: " + source, nameof(value));
            }
            return normalized;
        }

        private static string FirstEnvironmentBaseUrl()
        {
            var names = new[] { BaseUrlEnvName, UrlEnvName, LegacyBaseUrlEnvName };
            foreach (var name in names)
            {
                var value = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
            return null;
        }

        private static SettingsSnapshot ReadSettings(string installRoot)
        {
            var settingsPath = GetSettingsPath(installRoot);
            var snapshot = new SettingsSnapshot();
            if (!File.Exists(settingsPath))
            {
                return snapshot;
            }

            snapshot.Exists = true;
            IDictionary<string, object> parsed;
            try
            {
                parsed = new JavaScriptSerializer()
                    .DeserializeObject(File.ReadAllText(settingsPath)) as IDictionary<string, object>;
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException("Cloud settings.json is invalid: " + settingsPath, exception);
            }
            if (parsed == null)
            {
                throw new InvalidOperationException("Cloud settings.json is empty or not an object: " + settingsPath);
            }

            if (!parsed.ContainsKey("Cloud"))
            {
                // 安装器历史默认配置没有 Cloud 段：这是明确的旧默认，不是另一套配置回退。
                return snapshot;
            }

            snapshot.CloudSectionPresent = true;
            var cloud = parsed["Cloud"] as IDictionary<string, object>;
            if (cloud == null)
            {
                throw new InvalidOperationException("Cloud settings.json Cloud section is not an object: " + settingsPath);
            }

            snapshot.BaseUrl = ReadStringField(cloud, "BaseUrl", settingsPath);
            snapshot.ProductId = ReadStringField(cloud, "ProductId", settingsPath);
            if (!string.IsNullOrWhiteSpace(snapshot.BaseUrl))
            {
                snapshot.BaseUrl = NormalizeBaseUrl(snapshot.BaseUrl, settingsPath);
            }
            if (!string.IsNullOrWhiteSpace(snapshot.ProductId))
            {
                snapshot.ProductId = NormalizeProductId(snapshot.ProductId, settingsPath);
            }
            return snapshot;
        }

        private static string ReadStringField(
            IDictionary<string, object> cloud,
            string key,
            string settingsPath)
        {
            if (!cloud.ContainsKey(key))
            {
                return null;
            }
            var value = cloud[key] as string;
            if (value == null)
            {
                throw new InvalidOperationException(
                    "Cloud." + key + " must be a string in settings.json: " + settingsPath);
            }
            return value.Trim();
        }
    }
}
