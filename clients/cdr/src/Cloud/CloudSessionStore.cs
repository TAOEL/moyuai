using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Moyu.Cdr.Licensing;

namespace Moyu.Cdr.Cloud
{
    // Access and refresh tokens are only kept in a DPAPI-protected file owned by
    // the current Windows user. They are never exposed to WebView or logs.
    public sealed class CloudSessionStore
    {
        private static readonly byte[] Entropy =
            Encoding.UTF8.GetBytes("Moyu.Cdr.CloudSession.v1");
        // 旧品牌加密盐只用于一次性把旧会话搬到新目录，迁移后仍以新盐保护。
        private static readonly byte[] LegacyEntropy =
            Encoding.UTF8.GetBytes("DesignStudio.Cdr2024.CloudSession.v1");
        private static readonly string LegacyFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesignStudio",
            "Cloud",
            "session.dat");

        private readonly string _path;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        // legacyPath 仅供回归测试显式注入；默认路径才会自动寻找旧品牌会话。
        public CloudSessionStore(string path = null, string legacyPath = null)
        {
            _path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr",
                "Cloud",
                "session.dat");
            var legacy = legacyPath ?? (path == null ? LegacyFilePath : null);
            if (legacy != null)
            {
                LegacyStateMigration.TryMigrate(legacy, _path, LegacyEntropy, Entropy);
            }
        }

        public string FilePath
        {
            get { return _path; }
        }

        public CloudSessionState Load()
        {
            if (!File.Exists(_path))
            {
                return null;
            }
            var encrypted = File.ReadAllBytes(_path);
            var plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            var state = _serializer.Deserialize<CloudSessionState>(Encoding.UTF8.GetString(plaintext));
            if (state == null)
            {
                throw new CryptographicException("Cloud session document is invalid");
            }
            return state;
        }

        public void Save(CloudSessionState state)
        {
            if (state == null) throw new ArgumentNullException("state");
            state.UpdatedAt = DateTime.UtcNow;
            var payload = Encoding.UTF8.GetBytes(_serializer.Serialize(state));
            var protectedBytes = ProtectedData.Protect(payload, Entropy, DataProtectionScope.CurrentUser);
            AtomicFile.WriteAllBytes(_path, protectedBytes);
        }

        public void Clear()
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
    }
}
