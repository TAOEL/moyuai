using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DesignStudio.Cdr2024.Licensing
{
    // Offline license state is DPAPI-protected and atomically replaced.
    public sealed class OfflineLicenseStore
    {
        private static readonly byte[] Entropy =
            Encoding.UTF8.GetBytes("DesignStudio.Cdr2024.OfflineGrant.v1");
        private readonly string _path;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        public OfflineLicenseStore(string path = null)
        {
            _path = path ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesignStudio",
                "Licensing",
                "offline-grant.dat");
        }

        public string FilePath
        {
            get { return _path; }
        }

        public OfflineLicenseState Load()
        {
            if (!File.Exists(_path))
            {
                return null;
            }
            var encrypted = File.ReadAllBytes(_path);
            var plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            var document = _serializer.Deserialize<OfflineLicenseState>(Encoding.UTF8.GetString(plaintext));
            if (document == null || string.IsNullOrEmpty(document.GrantToken))
            {
                return null;
            }
            return document;
        }

        public void Save(OfflineLicenseState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException("state");
            }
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
