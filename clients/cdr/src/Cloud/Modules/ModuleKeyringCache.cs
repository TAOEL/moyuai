using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：离线 keyring 缓存不是永久信任。新安装最多 7 天、已安装最多 30 天；
    // 超过且无法刷新必须 fail-closed。lastSeenAt 用于发现系统时钟回拨，普通
    // 文件不能提供强防回滚，因此只作为边界保护而不是 TPM 级证明。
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
            public int KeyringVersion { get; set; }
        }

        public Result LoadCached(string cachePath, string rootKeysPath, bool installed, DateTime now)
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
            var maxAgeDays = installed ? InstalledMaxAgeDays : NewInstallMaxAgeDays;
            if (now - fetchedAt > TimeSpan.FromDays(maxAgeDays))
            {
                throw new ModuleTrustException(
                    "MODULE_KEYRING_STALE",
                    "cached keyring is older than " + maxAgeDays + " days");
            }
            var keyring = ModuleKeyringCodec.Parse(keyringJson);
            if (keyring.Version < version) throw Invalid("keyring version went backwards");
            var generatedAt = ParseUtcText(keyring.GeneratedAt, "keyring.generatedAt");
            if (generatedAt > now.AddMinutes(ClockToleranceMinutes)) throw Invalid("keyring generatedAt is in the future");
            var trust = ModuleTrustStore.LoadFromJson(keyringJson, File.ReadAllText(rootKeysPath, Utf8NoBom), now);
            return new Result
            {
                Trust = trust,
                KeyringJson = keyringJson,
                FetchedAt = fetchedAt,
                LastSeenAt = lastSeenAt,
                KeyringVersion = keyring.Version
            };
        }

        public Result SaveAndLoad(string cachePath, string keyringJson, string rootKeysPath, DateTime now)
        {
            var keyring = ModuleKeyringCodec.Parse(keyringJson);
            var previous = File.Exists(cachePath) ? ReadCache(cachePath) : null;
            if (previous != null)
            {
                var previousVersion = ReadInt(previous, "keyringVersion");
                if (keyring.Version < previousVersion)
                {
                    throw Invalid("refusing to replace keyring with an older version");
                }
                var previousFetchedAt = ParseUtc(previous, "fetchedAt");
                var generatedAt = ParseUtcText(keyring.GeneratedAt, "keyring.generatedAt");
                if (generatedAt < previousFetchedAt)
                {
                    throw Invalid("refusing to replace keyring with an older generatedAt");
                }
            }
            var trust = ModuleTrustStore.LoadFromJson(keyringJson, File.ReadAllText(rootKeysPath, Utf8NoBom), now);
            var cache = new Dictionary<string, object>
            {
                { "schema", "moyu.module.keyring-cache.v1" },
                { "fetchedAt", FormatUtc(now) },
                { "lastSeenAt", FormatUtc(now) },
                { "keyringVersion", keyring.Version },
                { "keyringJson", keyringJson }
            };
            WriteAtomic(cachePath, Serializer.Serialize(cache), now);
            return new Result
            {
                Trust = trust,
                KeyringJson = keyringJson,
                FetchedAt = now,
                LastSeenAt = now,
                KeyringVersion = keyring.Version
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
                var backup = cachePath + ".bak-" + now.ToString("yyyyMMddHHmmss");
                File.Move(cachePath, backup);
            }
            File.Move(temp, cachePath);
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
