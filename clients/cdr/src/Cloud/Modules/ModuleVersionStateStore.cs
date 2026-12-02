using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // 每个版本自己的启动成功记录。离线窗口按版本计算：从未 Ready 过算新装 7 天，
    // 曾 Ready 过算已安装 30 天；这样升级后不会继承旧版本的 30 天宽限期。
    public static class ModuleVersionStateStore
    {
        public const string FileName = "version-state.json";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public sealed class State
        {
            public string Version { get; set; }
            public DateTime? FirstReadyAt { get; set; }
            public DateTime? LastReadyAt { get; set; }
        }

        public static bool HasSuccessfulStart(string versionDirectory)
        {
            return Read(versionDirectory)?.FirstReadyAt != null;
        }

        public static int GetWindowDays(string versionDirectory)
        {
            return HasSuccessfulStart(versionDirectory)
                ? ModuleKeyringCache.InstalledMaxAgeDays
                : ModuleKeyringCache.NewInstallMaxAgeDays;
        }

        public static State Read(string versionDirectory)
        {
            var path = Path.Combine(versionDirectory, FileName);
            if (!File.Exists(path)) return null;
            try
            {
                var parsed = Serializer.DeserializeObject(File.ReadAllText(path, Utf8NoBom)) as IDictionary<string, object>;
                if (parsed == null) return null;
                var version = parsed.ContainsKey("version") ? parsed["version"] as string : null;
                return new State
                {
                    Version = version,
                    FirstReadyAt = ReadOptionalUtc(parsed, "firstReadyAt"),
                    LastReadyAt = ReadOptionalUtc(parsed, "lastReadyAt")
                };
            }
            catch
            {
                // 状态文件损坏时按“从未成功启动”处理，走 7 天更严格窗口，不升权。
                return null;
            }
        }

        public static void MarkReady(string versionDirectory, string version, DateTime now)
        {
            var state = Read(versionDirectory);
            var firstReadyAt = state?.FirstReadyAt ?? now;
            var document = new Dictionary<string, object>
            {
                { "schema", "moyu.module.version-state.v1" },
                { "version", version },
                { "firstReadyAt", FormatUtc(firstReadyAt) },
                { "lastReadyAt", FormatUtc(now) }
            };
            WriteAtomic(Path.Combine(versionDirectory, FileName), Serializer.Serialize(document));
        }

        private static DateTime? ReadOptionalUtc(IDictionary<string, object> source, string key)
        {
            var text = source.ContainsKey(key) ? source[key] as string : null;
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!DateTime.TryParseExact(
                text,
                "yyyy-MM-ddTHH:mm:ssZ",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsed))
            {
                throw new InvalidDataException(key + " must be UTC second");
            }
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        private static string FormatUtc(DateTime value)
        {
            return value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private static void WriteAtomic(string path, string content)
        {
            var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, content, Utf8NoBom);
            if (File.Exists(path))
            {
                var backup = path + ".bak-" + Guid.NewGuid().ToString("N");
                File.Replace(temp, path, backup, true);
            }
            else
            {
                File.Move(temp, path);
            }
        }
    }
}
