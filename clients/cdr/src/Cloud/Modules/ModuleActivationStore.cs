using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // 安装根布局：App 只放可替换的宿主/壳；Addons 和 Trust 在 App 外，
    // 这样安装器 -Force 替换 App 时不会删掉已安装模块、激活记录和公钥缓存。
    public static class ModuleLayout
    {
        public const string AddonsDirectoryName = "Addons";
        public const string ModuleDirectoryName = "Moyu.Cdr";
        public const string TrustDirectoryName = "Trust";

        // AddonShell 位于 <installRoot>\App\Moyu.Cdr.AddonShell.dll。CorelDRAW
        // 作为 AddIn 宿主时 AppDomain.BaseDirectory 是 CorelDRAW 进程目录，
        // 因此优先按 Shell 自己程序集的位置解析；调用方不要传宿主基目录。
        public static string ResolveInstallRootFromAssemblyPath(string assemblyPath)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath))
            {
                throw new ArgumentException("assemblyPath is required", "assemblyPath");
            }
            var directory = Path.GetDirectoryName(Path.GetFullPath(assemblyPath));
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("assemblyPath has no directory", "assemblyPath");
            }

            var resolved = ResolveInstallRoot(directory);
            if (!string.Equals(resolved, directory, StringComparison.OrdinalIgnoreCase))
            {
                return resolved;
            }

            // Host/Core 从 Addons\Moyu.Cdr\modules\<moduleId>\<version> 加载时，
            // 目录名字面量不是 App，需要向上找到 Addons\Moyu.Cdr\modules 这一层。
            var moduleRoot = TryResolveModuleInstallRoot(directory);
            return moduleRoot ?? resolved;
        }

        private static string TryResolveModuleInstallRoot(string directory)
        {
            var current = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            while (!string.IsNullOrWhiteSpace(current))
            {
                var leaf = Path.GetFileName(current);
                if (string.Equals(leaf, "modules", StringComparison.OrdinalIgnoreCase))
                {
                    var moduleDirectory = Path.GetDirectoryName(current);
                    var addonsDirectory = string.IsNullOrWhiteSpace(moduleDirectory)
                        ? null
                        : Path.GetDirectoryName(moduleDirectory);
                    if (!string.IsNullOrWhiteSpace(moduleDirectory) &&
                        !string.IsNullOrWhiteSpace(addonsDirectory) &&
                        string.Equals(Path.GetFileName(moduleDirectory), ModuleDirectoryName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Path.GetFileName(addonsDirectory), AddonsDirectoryName, StringComparison.OrdinalIgnoreCase))
                    {
                        var root = Path.GetDirectoryName(addonsDirectory);
                        if (!string.IsNullOrWhiteSpace(root)) return root;
                    }
                }
                current = Path.GetDirectoryName(current);
            }
            return null;
        }

        public static string ResolveInstallRoot(string baseDirectory)
        {
            var full = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var leaf = Path.GetFileName(full);
            if (string.Equals(leaf, "App", StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(full);
                if (!string.IsNullOrWhiteSpace(parent)) return parent;
            }
            return full;
        }

        public static string GetAddonRoot(string installRoot)
        {
            return Path.Combine(Path.GetFullPath(installRoot), AddonsDirectoryName, ModuleDirectoryName);
        }

        public static string GetModulesRoot(string installRoot)
        {
            return Path.Combine(GetAddonRoot(installRoot), "modules");
        }

        public static string GetBootstrapModuleRoot(string installRoot)
        {
            return Path.Combine(GetAddonRoot(installRoot), "bootstrap", "module");
        }

        public static string GetTrustRoot(string installRoot)
        {
            return Path.Combine(Path.GetFullPath(installRoot), TrustDirectoryName);
        }

        public static string GetKeyringCachePath(string installRoot)
        {
            return Path.Combine(GetTrustRoot(installRoot), "keyring-cache.json");
        }
    }

    public sealed class ModuleActivationRecord
    {
        public string ModuleKey { get; set; }
        public string Version { get; set; }
        public string PreviousVersion { get; set; }
        public string KeyId { get; set; }
        public DateTime ActivatedAt { get; set; }
        public DateTime SignedAt { get; set; }
    }

    public sealed class ModuleActivationAttempt
    {
        public string ModuleKey { get; set; }
        public string Version { get; set; }
        public string PreviousVersion { get; set; }
        public string KeyId { get; set; }
        public DateTime StartedAt { get; set; }
    }

    public sealed class ModuleActivationStore
    {
        public const string ActiveFileName = "active.json";
        public const string AttemptFileName = "activation-attempt.json";
        public const string FailureFileName = "startup-failure.json";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly string _addonRoot;

        public ModuleActivationStore(string installRoot)
        {
            _addonRoot = ModuleLayout.GetAddonRoot(installRoot);
        }

        public string ActivePath { get { return Path.Combine(_addonRoot, ActiveFileName); } }
        public string AttemptPath { get { return Path.Combine(_addonRoot, AttemptFileName); } }
        public string FailurePath { get { return Path.Combine(_addonRoot, FailureFileName); } }

        public ModuleActivationRecord ReadActive()
        {
            var parsed = ReadObject(ActivePath);
            if (parsed == null) return null;
            if (!string.Equals(ReadString(parsed, "schema"), "moyu.module.active.v1", StringComparison.Ordinal))
            {
                throw Invalid("active record schema is invalid");
            }
            return new ModuleActivationRecord
            {
                ModuleKey = ReadString(parsed, "moduleKey"),
                Version = ReadString(parsed, "version"),
                PreviousVersion = ReadOptionalString(parsed, "previousVersion"),
                KeyId = ReadString(parsed, "keyId"),
                ActivatedAt = ReadDateTime(parsed, "activatedAt"),
                SignedAt = ReadDateTime(parsed, "signedAt")
            };
        }

        public void WriteActive(ModuleActivationRecord record)
        {
            if (record == null) throw Invalid("active record is required");
            var document = new Dictionary<string, object>
            {
                { "schema", "moyu.module.active.v1" },
                { "moduleKey", record.ModuleKey },
                { "version", record.Version },
                { "previousVersion", record.PreviousVersion },
                { "keyId", record.KeyId },
                { "activatedAt", FormatUtc(record.ActivatedAt) },
                { "signedAt", FormatUtc(record.SignedAt) }
            };
            WriteAtomic(ActivePath, Serializer.Serialize(document));
        }

        public ModuleActivationAttempt ReadAttempt()
        {
            var parsed = ReadObject(AttemptPath);
            if (parsed == null) return null;
            if (!string.Equals(ReadString(parsed, "schema"), "moyu.module.activation-attempt.v1", StringComparison.Ordinal))
            {
                throw Invalid("activation attempt schema is invalid");
            }
            return new ModuleActivationAttempt
            {
                ModuleKey = ReadString(parsed, "moduleKey"),
                Version = ReadString(parsed, "version"),
                PreviousVersion = ReadOptionalString(parsed, "previousVersion"),
                KeyId = ReadString(parsed, "keyId"),
                StartedAt = ReadDateTime(parsed, "startedAt")
            };
        }

        public void BeginAttempt(ModuleActivationAttempt attempt)
        {
            if (attempt == null) throw Invalid("activation attempt is required");
            var document = new Dictionary<string, object>
            {
                { "schema", "moyu.module.activation-attempt.v1" },
                { "moduleKey", attempt.ModuleKey },
                { "version", attempt.Version },
                { "previousVersion", attempt.PreviousVersion },
                { "keyId", attempt.KeyId },
                { "startedAt", FormatUtc(attempt.StartedAt) }
            };
            WriteAtomic(AttemptPath, Serializer.Serialize(document));
        }

        public void ClearAttempt()
        {
            if (File.Exists(AttemptPath)) File.Delete(AttemptPath);
        }

        public void WriteStartupFailure(
            string failedVersion,
            string recoveredVersion,
            string reason,
            DateTime now)
        {
            var document = new Dictionary<string, object>
            {
                { "schema", "moyu.module.startup-failure.v1" },
                { "failedVersion", failedVersion },
                { "recoveredVersion", recoveredVersion },
                { "reason", reason },
                { "recordedAt", FormatUtc(now) }
            };
            WriteAtomic(FailurePath, Serializer.Serialize(document));
        }

        private static IDictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return Serializer.DeserializeObject(File.ReadAllText(path, Utf8NoBom)) as IDictionary<string, object>;
            }
            catch (Exception exception)
            {
                throw Invalid("activation record is corrupted: " + exception.Message);
            }
        }

        private static string ReadString(IDictionary<string, object> source, string key)
        {
            var value = source.ContainsKey(key) ? source[key] as string : null;
            if (string.IsNullOrWhiteSpace(value)) throw Invalid(key + " is missing");
            return value;
        }

        private static string ReadOptionalString(IDictionary<string, object> source, string key)
        {
            return source.ContainsKey(key) ? source[key] as string : null;
        }

        private static DateTime ReadDateTime(IDictionary<string, object> source, string key)
        {
            var text = ReadString(source, key);
            if (!DateTime.TryParse(text, null, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed))
            {
                throw Invalid(key + " is invalid");
            }
            return DateTime.SpecifyKind(parsed.ToUniversalTime(), DateTimeKind.Utc);
        }

        private static string FormatUtc(DateTime value)
        {
            return value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
        }

        private static void WriteAtomic(string path, string content)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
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

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MODULE_ACTIVATION_RECORD_INVALID", message);
        }
    }
}
