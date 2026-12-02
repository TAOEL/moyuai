using System;
using System.Collections.Generic;

namespace Moyu.Cdr.Cloud.Modules
{
    public interface IModuleKeyringOnlineSource
    {
        string FetchKeyringJson();
    }

    public sealed class CloudKeyringOnlineSource : IModuleKeyringOnlineSource
    {
        private readonly CloudApiClient _client;

        public CloudKeyringOnlineSource(string baseUrl)
        {
            _client = new CloudApiClient(baseUrl);
        }

        public CloudKeyringOnlineSource(CloudApiClient client)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            _client = client;
        }

        public string FetchKeyringJson()
        {
            return _client.FetchKeyringJson();
        }
    }

    // 点击插件和更新入口共用：先尝试在线刷新；只有明确断网/超时才允许回退
    // 到仍落在“按版本窗口”内的缓存。证书失败、坏签名、版本倒退/同版本变体
    // 都在这里直接向上抛，不进入离线分支。
    public sealed class ModuleKeyringRefreshService
    {
        private readonly IModuleKeyringOnlineSource _online;
        private readonly Func<string, bool, DateTime, ModuleKeyringCache.Result> _fallback;
        private readonly Func<string, string, DateTime, ModuleKeyringCache.Result> _save;

        public ModuleKeyringRefreshService(
            IModuleKeyringOnlineSource online,
            ModuleKeyringCache cache = null)
        {
            _online = online;
            var resolved = cache ?? new ModuleKeyringCache();
            _fallback = resolved.LoadCached;
            _save = resolved.SaveAndLoad;
        }

        // 测试装配注入临时的“已验根签名缓存”加载器；生产构造器始终使用
        // ModuleKeyringCache 的生产内置根，不暴露任意 root 文件入口。
        internal ModuleKeyringRefreshService(
            IModuleKeyringOnlineSource online,
            Func<string, bool, DateTime, ModuleKeyringCache.Result> fallback)
            : this(online, fallback, null)
        {
        }

        internal ModuleKeyringRefreshService(
            IModuleKeyringOnlineSource online,
            Func<string, bool, DateTime, ModuleKeyringCache.Result> fallback,
            Func<string, string, DateTime, ModuleKeyringCache.Result> save)
        {
            _online = online;
            _fallback = fallback;
            _save = save;
        }

        public ModuleKeyringCache.Result Refresh(
            string cachePath,
            bool installed,
            DateTime now)
        {
            try
            {
                var keyringJson = _online.FetchKeyringJson();
                var result = _save(cachePath, keyringJson, now);
                ModuleRuntimeGuard.ObserveTrust(result.Trust);
                return result;
            }
            catch (CloudApiException exception)
            {
                if (!CloudTransportErrorClassifier.AllowsCacheFallback(exception)) throw;
                var cached = _fallback(cachePath, installed, now);
                ModuleRuntimeGuard.ObserveTrust(cached.Trust);
                return cached;
            }
        }
    }
}
