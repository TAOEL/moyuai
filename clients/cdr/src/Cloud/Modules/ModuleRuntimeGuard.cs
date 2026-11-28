using System;

namespace Moyu.Cdr.Cloud.Modules
{
    // 进程内“当前实际运行版本”的签名密钥状态。keyring 刷新拿到吊销信息后，
    // 即使 active.json 已经指向待重启的新版本，也必须立刻拦住当前进程里
    // 正在运行的旧版本后续受控命令。
    public static class ModuleRuntimeGuard
    {
        private static readonly object Sync = new object();
        private static string _moduleKey;
        private static string _version;
        private static string _keyId;
        private static string _blockReason;
        private static Func<ModuleTrustStore> _trustRefresh;

        public static void MarkRunning(
            string moduleKey,
            string version,
            string keyId,
            ModuleTrustStore trust)
        {
            lock (Sync)
            {
                _moduleKey = moduleKey;
                _version = version;
                _keyId = keyId;
                _blockReason = null;
                if (trust != null && !string.IsNullOrWhiteSpace(keyId))
                {
                    var status = ReadStatus(trust, keyId);
                    if (string.Equals(status, "revoked", StringComparison.Ordinal))
                    {
                        _blockReason = "MODULE_SIGNING_KEY_REVOKED";
                    }
                }
            }
        }

        public static void ClearRunning()
        {
            lock (Sync)
            {
                _moduleKey = null;
                _version = null;
                _keyId = null;
                _blockReason = null;
            }
        }

        public static void ObserveTrust(ModuleTrustStore trust)
        {
            lock (Sync)
            {
                if (trust == null || string.IsNullOrWhiteSpace(_keyId)) return;
                var status = ReadStatus(trust, _keyId);
                if (string.Equals(status, "revoked", StringComparison.Ordinal))
                {
                    _blockReason = "MODULE_SIGNING_KEY_REVOKED";
                }
            }
        }

        // 运行中收到新的 keyring（例如用户打开模块列表触发刷新）时，用当前进程
        // 实际运行的版本重新判断；刷新失败不能把业务命令全部卡死，只保留旧状态。
        public static void RefreshTrust()
        {
            Func<ModuleTrustStore> refresh;
            lock (Sync) refresh = _trustRefresh;
            if (refresh == null) return;
            var trust = refresh();
            ObserveTrust(trust);
        }

        public static void SetTrustRefresh(Func<ModuleTrustStore> refresh)
        {
            lock (Sync) _trustRefresh = refresh;
        }

        public static bool IsBlocked
        {
            get
            {
                lock (Sync)
                {
                    return !string.IsNullOrWhiteSpace(_blockReason);
                }
            }
        }

        public static string CurrentVersion
        {
            get
            {
                lock (Sync)
                {
                    return _version;
                }
            }
        }

        public static string BlockReason
        {
            get
            {
                lock (Sync)
                {
                    return _blockReason;
                }
            }
        }

        public static void EnsureAllowed()
        {
            string reason;
            string version;
            lock (Sync)
            {
                reason = _blockReason;
                version = _version;
            }
            if (!string.IsNullOrWhiteSpace(reason))
            {
                throw new ModuleTrustException(
                    reason,
                    "current running module version is blocked: " + (version ?? "unknown"));
            }
        }

        internal static void ResetForTests()
        {
            ClearRunning();
            lock (Sync) _trustRefresh = null;
        }

        private static string ReadStatus(ModuleTrustStore trust, string keyId)
        {
            try
            {
                return trust.GetKeyStatus(keyId);
            }
            catch (ModuleTrustException)
            {
                // 新 keyring 不再包含当前运行版本使用的密钥，同样不能继续放行。
                return "revoked";
            }
        }
    }
}
