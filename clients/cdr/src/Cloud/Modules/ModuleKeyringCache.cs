using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：离线 keyring 缓存不是永久信任。窗口由“当前版本是否曾成功 Ready”
    // 决定：新装最多 7 天，已安装最多 30 天。fetchedAt 和 keyring.generatedAt
    // 必须同时落在窗口内，防止“旧清单最近才下载”绕过年龄限制。
    public sealed class ModuleKeyringCache
    {
        public const int NewInstallMaxAgeDays = 7;
        public const int InstalledMaxAgeDays = 30;
        public const int ClockToleranceMinutes = 5;
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public sealed class Result
        {
            public ModuleTrustStore Trust { get; set; }
            public string KeyringJson { get; set; }
            public DateTime FetchedAt { get; set; }
            public DateTime LastSeenAt { get; set; }
            public DateTime GeneratedAt { get; set; }
            public int KeyringVersion { get; set; }
            public string KeyringFingerprint { get; set; }
            public bool UsedCacheFallback { get; set; }
        }

        public Result LoadCached(string cachePath, bool installed, DateTime now)
        {
            return LoadCachedCore(cachePath, ModuleRootTrust.LoadProductionRootsJson(), installed, now);
        }

        private Result LoadCachedCore(string cachePath, string rootsJson, bool installed, DateTime now)
        {
            var cache = ReadCache(cachePath);
            var fetchedAt = ParseUtc(cache, "fetchedAt");
            var lastSeenAt = ParseUtc(cache, "lastSeenAt");
            var version = ReadInt(cache, "keyringVersion");
            var keyringJson = ReadString(cache, "keyringJson");
            if (fetchedAt > now.AddMinutes(ClockToleranceMinutes) ||
                lastSeenAt > now.AddMinutes(ClockToleranceMinutes))
            {
                throw Invalid("cache timestamp is in the future");
            }
            if (lastSeenAt < fetchedAt) throw Invalid("cache lastSeenAt precedes fetchedAt");
            if (now < lastSeenAt.AddMinutes(-ClockToleranceMinutes))
            {
                throw new ModuleTrustException("MODULE_CLOCK_ROLLBACK", "system clock moved backwards beyond tolerance");
            }
            var keyring = ModuleKeyringCodec.Parse(keyringJson);
            if (keyring.Version < version) throw Invalid("keyring version went backwards");
            var generatedAt = ParseUtcText(keyring.GeneratedAt, "keyring.generatedAt");
            if (generatedAt > now.AddMinutes(ClockToleranceMinutes)) throw Invalid("keyring generatedAt is in the future");

            var maxAgeDays = installed ? InstalledMaxAgeDays : NewInstallMaxAgeDays;
            var maxAge = TimeSpan.FromDays(maxAgeDays);
            if (now - fetchedAt > maxAge)
            {
                throw new ModuleTrustException(
                    "MODULE_KEYRING_STALE",
                    "cached keyring fetchedAt is older than " + maxAgeDays + " days");
            }
            if (now - generatedAt > maxAge)
            {
                // 发布方可以用“刚生成但内容很旧”的清单伪装新鲜；这里按清单实际
                // 生成时间计算年龄，和 fetchedAt 同时卡住。
                throw new ModuleTrustException(
                    "MODULE_KEYRING_STALE",
                    "cached keyring generatedAt is older than " + maxAgeDays + " days");
            }

            var trust = ModuleTrustStore.LoadFromJson(keyringJson, rootsJson, now);
            return new Result
            {
                Trust = trust,
                KeyringJson = keyringJson,
                FetchedAt = fetchedAt,
                LastSeenAt = lastSeenAt,
                GeneratedAt = generatedAt,
                KeyringVersion = keyring.Version,
                KeyringFingerprint = ModuleHashes.Sha256Hex(ModuleKeyringCodec.Canonicalize(keyring)),
                UsedCacheFallback = true
            };
        }

        public Result SaveAndLoad(string cachePath, string keyringJson, DateTime now)
        {
            return SaveAndLoadCore(cachePath, keyringJson, ModuleRootTrust.LoadProductionRootsJson(), now);
        }

        private Result SaveAndLoadCore(string cachePath, string keyringJson, string rootsJson, DateTime now)
        {
            var keyring = ModuleKeyringCodec.Parse(keyringJson);
            var generatedAt = ParseUtcText(keyring.GeneratedAt, "keyring.generatedAt");
            if (generatedAt > now.AddMinutes(ClockToleranceMinutes))
            {
                throw Invalid("keyring generatedAt is in the future");
            }
            var fingerprint = ModuleHashes.Sha256Hex(ModuleKeyringCodec.Canonicalize(keyring));
            var previous = File.Exists(cachePath) ? ReadCache(cachePath) : null;
            if (previous != null)
            {
                var previousVersion = ReadInt(previous, "keyringVersion");
                var previousKeyringJson = ReadString(previous, "keyringJson");
                var previousKeyring = ModuleKeyringCodec.Parse(previousKeyringJson);
                var previousFingerprint = ModuleHashes.Sha256Hex(ModuleKeyringCodec.Canonicalize(previousKeyring));
                var previousGeneratedAt = ParseUtcText(previousKeyring.GeneratedAt, "previous.keyring.generatedAt");
                if (keyring.Version < previousVersion)
                {
                    throw new ModuleTrustException(
                        "MODULE_KEYRING_ROLLBACK",
                        "refusing to replace keyring with an older version");
                }
                if (keyring.Version == previousVersion &&
                    !string.Equals(fingerprint, previousFingerprint, StringComparison.Ordinal))
                {
                    // 同版本内容变化无法区分“正常刷新”和“回滚/替换攻击”，
                    // 发布方必须递增 keyring 版本才能下发吊销或轮换。
                    throw new ModuleTrustException(
                        "MODULE_KEYRING_VERSION_REUSED",
                        "keyring version was reused with different content; publisher must increment version");
                }
                if (generatedAt < previousGeneratedAt)
                {
                    throw new ModuleTrustException(
                        "MODULE_KEYRING_GENERATED_AT_ROLLBACK",
                        "refusing to replace keyring with an older generatedAt");
                }
            }
            var trust = ModuleTrustStore.LoadFromJson(keyringJson, rootsJson, now);
            var cache = new Dictionary<string, object>
            {
                { "schema", "moyu.module.keyring-cache.v1" },
                { "fetchedAt", FormatUtc(now) },
                { "lastSeenAt", FormatUtc(now) },
                { "keyringVersion", keyring.Version },
                { "keyringJson", keyringJson },
                { "generatedAt", FormatUtc(generatedAt) },
                { "keyringFingerprint", fingerprint }
            };
            WriteAtomic(cachePath, Serializer.Serialize(cache), now);
            return new Result
            {
                Trust = trust,
                KeyringJson = keyringJson,
                FetchedAt = now,
                LastSeenAt = now,
                GeneratedAt = generatedAt,
                KeyringVersion = keyring.Version,
                KeyringFingerprint = fingerprint,
                UsedCacheFallback = false
            };
        }

        public void Touch(string cachePath, DateTime now)
        {
            var cache = ReadCache(cachePath);
            var lastSeenAt = ParseUtc(cache, "lastSeenAt");
            if (now < lastSeenAt.AddMinutes(-ClockToleranceMinutes))
            {
                throw new ModuleTrustException("MODULE_CLOCK_ROLLBACK", "system clock moved backwards beyond tolerance");
            }
            cache["lastSeenAt"] = FormatUtc(now);
            WriteAtomic(cachePath, Serializer.Serialize(cache), now);
        }

        private static IDictionary<string, object> ReadCache(string cachePath)
        {
            if (!File.Exists(cachePath)) throw new ModuleTrustException("MODULE_KEYRING_CACHE_MISSING", "keyring cache is missing");
            try
            {
                var cache = Serializer.DeserializeObject(File.ReadAllText(cachePath, Utf8NoBom)) as IDictionary<string, object>;
                if (cache == null || ReadString(cache, "schema") != "moyu.module.keyring-cache.v1")
                {
                    throw Invalid("keyring cache schema is invalid");
                }
                return cache;
            }
            catch (ModuleTrustException) { throw; }
            catch (Exception exception)
            {
                throw Invalid("keyring cache is corrupted: " + exception.Message);
            }
        }

        private static void WriteAtomic(string cachePath, string content, DateTime now)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(cachePath));
            Directory.CreateDirectory(directory);
            var temp = cachePath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, content, Utf8NoBom);
            if (File.Exists(cachePath))
            {
                // File.Replace 是原子替换，不会出现“旧文件已移走、新文件还没到”的
                // 空窗；backup 只用于故障排查，不参与信任判断。
                var backup = cachePath + ".bak-" + now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N");
                try
                {
                    File.Replace(temp, cachePath, backup, true);
                }
                catch (PlatformNotSupportedException)
                {
                    File.Move(cachePath, backup);
                    File.Move(temp, cachePath);
                }
            }
            else
            {
                File.Move(temp, cachePath);
            }
        }

        private static DateTime ParseUtc(IDictionary<string, object> source, string key)
        {
            return ParseUtcText(ReadString(source, key), key);
        }

        private static DateTime ParseUtcText(string text, string label)
        {
            if (text.Length != 20 || !text.EndsWith("Z", StringComparison.Ordinal) ||
                !DateTime.TryParseExact(text, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            {
                throw Invalid(label + " must be UTC second");
            }
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        private static string FormatUtc(DateTime now)
        {
            return now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private static int ReadInt(IDictionary<string, object> source, string key)
        {
            var value = source != null && source.ContainsKey(key) ? source[key] : null;
            if (value is int) return (int)value;
            if (value is long) return checked((int)(long)value);
            throw Invalid(key + " must be an integer");
        }

        private static string ReadString(IDictionary<string, object> source, string key)
        {
            var value = source != null && source.ContainsKey(key) ? source[key] as string : null;
            if (string.IsNullOrWhiteSpace(value)) throw Invalid(key + " is missing");
            return value;
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MODULE_KEYRING_CACHE_INVALID", message);
        }
    }
}
